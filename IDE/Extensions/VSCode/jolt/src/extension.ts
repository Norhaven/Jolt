import * as vscode from 'vscode';
import { JoltCodeActionProvider } from './codeActions';
import { CustomMethodsService } from './customMethodsService';
import { InputPathsController } from './inputPaths';
import { ExpressionContext, getExpressionContext, getStringLocation } from './language/context';
import { getFormattingEdits, OffsetRange } from './language/formatting';
import { getMethodReferenceAt } from './language/hover';
import { formatDocumentation, formatParameters, formatSignature, getMethodCompletions, getNamespaceCompletions, isAfterNamespaceQualifier } from './language/methodCompletions';
import { getCallContext } from './language/signatureHelp';
import { getSemanticTokens, tokenModifiers, tokenTypes } from './language/semanticTokens';
import { getMatchCaseSurroundings, getPropertyPosition, isInEmptyMatchCase, isInMatchCase, matchCaseSnippets, statementSnippets } from './language/statementSnippets';
import { getDocumentSymbols, JoltSymbol, JoltSymbolKind } from './language/symbols';
import { LibraryMethod, resolveMethod } from './language/library';
import {
	formatVariableDocumentation,
	getVariableCompletions,
	getVariableOccurrences,
	getVariableReferenceAt,
	isValidVariableName,
	Span,
	VariableBinding,
	VariableReference
} from './language/variables';
import { LanguageServerController } from './languageServer';
import { JoltLibraryVersions } from './libraryVersion';
import { registerCreateMethodsFileCommand } from './methodsFile';
import { registerNewTransformerCommand } from './newTransformer';
import { PreviewController } from './preview';
import { JoltRefactoringProvider } from './refactorings';
import { registerWalkthroughPageCommand } from './walkthroughPages';
import { JoltStatus, restartCommand, showOutputCommand } from './status';
import { TransformerNavigation } from './transformerNavigation';
import { WorkspaceValidator } from './workspaceValidation';

/** Opens the extension's Getting Started walkthrough. */
const getStartedCommand = 'jolt.getStarted';
const walkthroughId = 'Norhaven.jolt#jolt.gettingStarted';

let languageServer: LanguageServerController | undefined;

export function activate(context: vscode.ExtensionContext): void {
	const methods = new CustomMethodsService();
	const server = new LanguageServerController(context, methods);
	const selector: vscode.DocumentSelector = { language: 'jolt' };
	const formatter = new JoltFormattingProvider();
	const semanticTokens = new JoltSemanticTokensProvider(methods);
	const navigation = new TransformerNavigation(methods);
	const preview = new PreviewController(context, server, methods, navigation);
	const versions = new JoltLibraryVersions(context, server);
	const refactorings = new JoltRefactoringProvider(server);

	languageServer = server;

	context.subscriptions.push(
		methods,
		server,
		versions,
		new JoltStatus(server, methods, versions),
		preview,
		new InputPathsController(preview),
		navigation,
		// Created before the server starts, so that it sees the server start and can validate the workspace then.
		new WorkspaceValidator(server, methods),
		vscode.commands.registerCommand(restartCommand, () => server.restart()),
		vscode.commands.registerCommand(showOutputCommand, () => server.output.show()),
		vscode.languages.registerCompletionItemProvider(selector, new JoltCompletionProvider(methods), '#', '>', '@', '{', '.'),
		vscode.languages.registerHoverProvider(selector, new JoltHoverProvider(methods)),
		vscode.languages.registerDefinitionProvider(selector, new JoltDefinitionProvider(methods)),
		vscode.languages.registerRenameProvider(selector, new JoltRenameProvider()),
		vscode.languages.registerReferenceProvider(selector, new JoltReferenceProvider()),
		vscode.languages.registerDocumentHighlightProvider(selector, new JoltDocumentHighlightProvider()),
		vscode.languages.registerCodeActionsProvider(selector, new JoltCodeActionProvider(methods), JoltCodeActionProvider.metadata),
		refactorings,
		vscode.languages.registerCodeActionsProvider(selector, refactorings, JoltRefactoringProvider.metadata),
		registerNewTransformerCommand(),
		registerCreateMethodsFileCommand(methods),
		registerWalkthroughPageCommand(context.extensionUri),
		vscode.commands.registerCommand(getStartedCommand, () => vscode.commands.executeCommand('workbench.action.openWalkthrough', walkthroughId, false)),
		vscode.languages.registerSignatureHelpProvider(
			selector,
			new JoltSignatureHelpProvider(methods),
			{ triggerCharacters: ['('], retriggerCharacters: [','] }),
		vscode.languages.registerDocumentFormattingEditProvider(selector, formatter),
		vscode.languages.registerDocumentRangeFormattingEditProvider(selector, formatter),
		vscode.languages.registerDocumentSymbolProvider(selector, new JoltDocumentSymbolProvider()),
		semanticTokens,
		vscode.languages.registerDocumentSemanticTokensProvider(selector, semanticTokens, JoltSemanticTokensProvider.legend));

	// Completions and hover don't depend on the language server, so they work while it starts (or if it can't).
	void languageServer.update();
}

export function deactivate(): Promise<void> | undefined {
	// Stopping the server asks it to shut down and exit, rather than leaving the process to be ended.
	return languageServer?.stop();
}

class JoltCompletionProvider implements vscode.CompletionItemProvider {
	constructor(private readonly methods: CustomMethodsService) {
	}

	async provideCompletionItems(
		document: vscode.TextDocument,
		position: vscode.Position,
		_token: vscode.CancellationToken,
		context: vscode.CompletionContext
	): Promise<vscode.CompletionItem[] | undefined> {
		// Typing the opening brace of a #match case offers its cases, and nothing else (such as within an expression).
		if (context.triggerCharacter === '{') {
			return isInEmptyMatchCase(document.getText(), document.offsetAt(position))
				? getStatementSnippetCompletions(document, position)
				: undefined;
		}

		const text = document.getText();
		const offset = document.offsetAt(position);

		// Typing the dot after a namespace (e.g. "#acme.") offers the methods in it, and a dot anywhere else (such as
		// within a path) offers nothing.
		if (context.triggerCharacter === '.') {
			const dotContext = getExpressionContext(text, offset);

			return dotContext && isAfterNamespaceQualifier(dotContext.textBeforeCursor)
				? this.getMethodCompletionItems(document, position, dotContext)
				: undefined;
		}

		const variableCompletions = getVariableCompletions(document.getText(), document.offsetAt(position));

		if (variableCompletions) {
			const range = new vscode.Range(position.translate(0, -variableCompletions.replaceLength), position);

			// A property name being typed as "@ is a variable declaration, which can be completed with its value.
			return [...getStatementSnippetCompletions(document, position) ?? [], ...variableCompletions.variables.map((variable, index) => {
				const item = new vscode.CompletionItem(
					{ label: `@${variable.name}`, description: variable.description },
					vscode.CompletionItemKind.Variable);

				item.range = range;
				// Keeps the innermost variables at the top, rather than sorting alphabetically.
				item.sortText = String(index).padStart(4, '0');

				return item;
			})];
		}

		const expressionContext = getExpressionContext(document.getText(), document.offsetAt(position));

		// Outside of a string, whole statements can be inserted where a property would go.
		if (!expressionContext) {
			return getStatementSnippetCompletions(document, position);
		}

		const methodCompletions = await this.getMethodCompletionItems(document, position, expressionContext);

		// A property name being typed (e.g. "#fore") can also be replaced by a whole statement, value included.
		const statementCompletions = getStatementSnippetCompletions(document, position) ?? [];

		return methodCompletions && [...statementCompletions, ...methodCompletions];
	}

	private async getMethodCompletionItems(
		document: vscode.TextDocument,
		position: vscode.Position,
		expressionContext: ExpressionContext
	): Promise<vscode.CompletionItem[] | undefined> {
		const includeUnsafeMethods = vscode.workspace
			.getConfiguration('jolt', document)
			.get<boolean>('completion.includeUnsafeMethods', false);

		const methods = await this.methods.getMethodsFor(document);
		const completions = getMethodCompletions(expressionContext, methods, { includeUnsafeMethods });

		if (!completions) {
			return undefined;
		}

		// The namespaces in use, one level at a time, which insert their dot and open completions again for what's in them.
		const namespaceItems = (getNamespaceCompletions(expressionContext, methods, { includeUnsafeMethods }) ?? []).map(completion => {
			const item = new vscode.CompletionItem(
				{
					label: completion.namespace,
					description: `namespace (${completion.methodCount} ${completion.methodCount === 1 ? 'method' : 'methods'})`
				},
				vscode.CompletionItemKind.Module);

			item.filterText = completion.namespace;
			item.insertText = completion.insertText;
			item.range = new vscode.Range(position.translate(0, -completion.replaceLength), position);
			item.command = { title: 'Show the namespaces and methods within it', command: 'editor.action.triggerSuggest' };

			return item;
		});

		return [...namespaceItems, ...completions.map(completion => {
			const signature = formatSignature(completion.method, completion.isPiped);
			const item = new vscode.CompletionItem(
				{
					label: completion.name,
					detail: signature.substring(completion.method.name.length),
					description: completion.method.source ?? (completion.method.isUnsafe ? 'unsafe' : undefined)
				},
				vscode.CompletionItemKind.Function);

			// Filtered by the name it's offered by, which is what's typed: qualified only once a namespace is being typed.
			item.filterText = completion.name;
			item.insertText = new vscode.SnippetString(completion.snippet);
			item.range = new vscode.Range(position.translate(0, -completion.replaceLength), position);
			item.documentation = new vscode.MarkdownString(formatDocumentation(completion.method));

			return item;
		})];
	}
}

function getStatementSnippetCompletions(document: vscode.TextDocument, position: vscode.Position): vscode.CompletionItem[] | undefined {
	const property = getPropertyPosition(document.getText(), document.offsetAt(position));

	if (!property) {
		return undefined;
	}

	const text = document.getText();
	const offset = document.offsetAt(position);

	// Within a #match case, only #is and #given can be written, rather than the statements of a transformer, and a
	// whole case only where the case has no other property.
	const snippets = !isInMatchCase(text, offset)
		? statementSnippets
		: isInEmptyMatchCase(text, offset) ? matchCaseSnippets : [];

	// A match case is set apart from the braces around it by a space on either side, for readability, and ends with
	// the cursor after its closing brace, where a comma would be typed to add another case.
	const surroundings = snippets === matchCaseSnippets
		? getMatchCaseSurroundings(text, offset - property.replaceLength, offset + property.replaceAfterLength)
		: { before: '', after: '', extraReplaceLength: 0 };
	const range = new vscode.Range(
		position.translate(0, -property.replaceLength),
		position.translate(0, property.replaceAfterLength + surroundings.extraReplaceLength));

	return snippets.map(snippet => {
		const item = new vscode.CompletionItem({ label: snippet.label, description: snippet.description }, vscode.CompletionItemKind.Snippet);

		item.insertText = new vscode.SnippetString(surroundings.before + snippet.body + (property.needsTrailingComma ? ',' : '') + surroundings.after);
		item.range = range;
		// Completions are filtered by the text from the start of the range, which includes an opening quote when the
		// snippet replaces a property name being typed.
		item.filterText = property.labelPrefix + snippet.label;
		// Within a property name, these come before the methods that only complete the name.
		item.sortText = ' ' + snippet.label;
		item.documentation = new vscode.MarkdownString().appendCodeblock(formatSnippetPreview(snippet.body), 'json');

		if (property.leadingCommaOffset !== undefined) {
			const commaPosition = document.positionAt(property.leadingCommaOffset);

			item.additionalTextEdits = [vscode.TextEdit.insert(commaPosition, ',')];
		}

		return item;
	});
}

/**
 * Shows a snippet as the text it inserts, with its placeholders' default values and four-space indentation.
 */
function formatSnippetPreview(body: string): string {
	return body
		.replace(/\$\{\d+:((?:[^}\\]|\\.)*)\}/g, '$1')
		.replace(/\\(.)/g, '$1')
		.replace(/\t/g, '    ');
}

class JoltHoverProvider implements vscode.HoverProvider {
	constructor(private readonly methods: CustomMethodsService) {
	}

	async provideHover(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.Hover | undefined> {
		const variable = getVariableReferenceAt(document.getText(), document.offsetAt(position));

		if (variable) {
			// An undeclared variable is reported by validation, so there is nothing more to show for it here.
			return variable.binding && new vscode.Hover(
				new vscode.MarkdownString(formatVariableDocumentation(variable.binding)),
				// The "@" is included, as it is part of the reference.
				toRange(document, { start: variable.span.start - 1, end: variable.span.end }));
		}

		const found = await findMethodAt(this.methods, document, position);

		return found && new vscode.Hover(new vscode.MarkdownString(formatDocumentation(found.method)), found.range);
	}
}

class JoltDefinitionProvider implements vscode.DefinitionProvider {
	constructor(private readonly methods: CustomMethodsService) {
	}

	async provideDefinition(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.Location | undefined> {
		const variable = getVariableReferenceAt(document.getText(), document.offsetAt(position));

		if (variable) {
			const declaration = variable.binding?.declaration;

			return declaration && new vscode.Location(document.uri, toRange(document, declaration));
		}

		// Standard library methods have no definition to go to, as they are built into Jolt.
		const definition = (await findMethodAt(this.methods, document, position))?.method.definition;

		return definition && new vscode.Location(
			vscode.Uri.parse(definition.path),
			new vscode.Range(definition.start.line, definition.start.character, definition.end.line, definition.end.character));
	}
}

class JoltReferenceProvider implements vscode.ReferenceProvider {
	provideReferences(document: vscode.TextDocument, position: vscode.Position, context: vscode.ReferenceContext): vscode.Location[] | undefined {
		const binding = getVariableReferenceAt(document.getText(), document.offsetAt(position))?.binding;
		const declaration = binding?.declaration;

		if (!binding || !declaration) {
			return undefined;
		}

		return getVariableOccurrences(document.getText(), binding)
			.filter(x => context.includeDeclaration || x.start !== declaration.start)
			.map(x => new vscode.Location(document.uri, toRange(document, x)));
	}
}

class JoltDocumentHighlightProvider implements vscode.DocumentHighlightProvider {
	provideDocumentHighlights(document: vscode.TextDocument, position: vscode.Position): vscode.DocumentHighlight[] | undefined {
		const binding = getVariableReferenceAt(document.getText(), document.offsetAt(position))?.binding;
		const declaration = binding?.declaration;

		if (!binding || !declaration) {
			return getWordHighlights(document, position);
		}

		// Other variables that share the name (e.g. a lambda parameter shadowing an outer variable) aren't highlighted.
		return getVariableOccurrences(document.getText(), binding).map(x => new vscode.DocumentHighlight(
			toRange(document, x),
			x.start === declaration.start ? vscode.DocumentHighlightKind.Write : vscode.DocumentHighlightKind.Read));
	}
}

/**
 * Highlights the other occurrences of the word at a position, as VS Code does when no provider highlights anything,
 * so that providing variable highlights doesn't stop words such as method names from being highlighted.
 */
function getWordHighlights(document: vscode.TextDocument, position: vscode.Position): vscode.DocumentHighlight[] | undefined {
	const wordRange = document.getWordRangeAtPosition(position);

	if (!wordRange) {
		return undefined;
	}

	const word = document.getText(wordRange);
	const occurrences = new RegExp(`(?<![\\w])${word.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?![\\w])`, 'g');

	return [...document.getText().matchAll(occurrences)].map(x => new vscode.DocumentHighlight(
		new vscode.Range(document.positionAt(x.index), document.positionAt(x.index + word.length)),
		vscode.DocumentHighlightKind.Text));
}

class JoltRenameProvider implements vscode.RenameProvider {
	prepareRename(document: vscode.TextDocument, position: vscode.Position): { range: vscode.Range; placeholder: string } {
		const variable = getRenameableVariable(document, position);

		return { range: toRange(document, variable.span), placeholder: variable.name };
	}

	provideRenameEdits(document: vscode.TextDocument, position: vscode.Position, newName: string): vscode.WorkspaceEdit {
		const variable = getRenameableVariable(document, position);
		// The "@" is not part of the name, but is accepted in case it is typed out of habit.
		const name = newName.trim().replace(/^@/, '');

		if (!isValidVariableName(name)) {
			throw new Error(`"${newName}" is not a valid variable name. Use letters, digits and underscores, not starting with a digit.`);
		}

		const edit = new vscode.WorkspaceEdit();

		for (const occurrence of getVariableOccurrences(document.getText(), variable.binding)) {
			edit.replace(document.uri, toRange(document, occurrence), name);
		}

		return edit;
	}
}

/**
 * Gets the variable at the given position, which must be declared within the document for it to be renamed.
 */
function getRenameableVariable(document: vscode.TextDocument, position: vscode.Position): VariableReference & { binding: VariableBinding } {
	const variable = getVariableReferenceAt(document.getText(), document.offsetAt(position));

	if (!variable) {
		throw new Error('Only variables can be renamed.');
	}

	if (!variable.binding) {
		throw new Error(`@${variable.name} is not declared here, so it cannot be renamed.`);
	}

	if (!variable.binding.declaration) {
		throw new Error(`@${variable.name} is provided by Jolt, so it cannot be renamed.`);
	}

	return { ...variable, binding: variable.binding };
}

/**
 * Finds the method that a "#name" reference at the given position calls, along with the reference's range.
 */
async function findMethodAt(
	methods: CustomMethodsService,
	document: vscode.TextDocument,
	position: vscode.Position): Promise<{ method: LibraryMethod; range: vscode.Range } | undefined> {

	const reference = getMethodReferenceAt(document.getText(), document.offsetAt(position));

	if (!reference) {
		return undefined;
	}

	const method = resolveMethod(await methods.getMethodsFor(document), reference.name);

	return method && { method, range: toRange(document, reference) };
}

function toRange(document: vscode.TextDocument, span: Span): vscode.Range {
	return new vscode.Range(document.positionAt(span.start), document.positionAt(span.end));
}

class JoltSignatureHelpProvider implements vscode.SignatureHelpProvider {
	constructor(private readonly methods: CustomMethodsService) {
	}

	async provideSignatureHelp(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.SignatureHelp | undefined> {
		const location = getStringLocation(document.getText(), document.offsetAt(position));
		const call = location && getCallContext(location.textBeforeCursor);

		if (!call) {
			return undefined;
		}

		const methods = await this.methods.getMethodsFor(document);
		const method = resolveMethod(methods, call.name);

		if (!method) {
			return undefined;
		}

		const signature = new vscode.SignatureInformation(
			'#' + formatSignature(method, call.isPiped, { withTypes: true }),
			method.description ? new vscode.MarkdownString(method.description) : undefined);

		// Parameters are identified by their position within the label, which starts with "#name(" and separates them with ", ".
		let start = method.name.length + 2;

		signature.parameters = formatParameters(method, call.isPiped, { withTypes: true }).map(label => {
			const parameter = new vscode.ParameterInformation([start, start + label.length]);

			start += label.length + 2;

			return parameter;
		});

		// A variadic parameter is always last, and takes every remaining argument.
		const parameters = method.parameters.slice(call.isPiped ? 1 : 0);
		const isLastVariadic = parameters[parameters.length - 1]?.isVariadic === true;

		signature.activeParameter = isLastVariadic ? Math.min(call.argumentIndex, parameters.length - 1) : call.argumentIndex;

		const help = new vscode.SignatureHelp();

		help.signatures = [signature];
		help.activeSignature = 0;

		return help;
	}
}

class JoltFormattingProvider implements vscode.DocumentFormattingEditProvider, vscode.DocumentRangeFormattingEditProvider {
	provideDocumentFormattingEdits(document: vscode.TextDocument, options: vscode.FormattingOptions): vscode.TextEdit[] {
		return this.format(document, undefined, options);
	}

	provideDocumentRangeFormattingEdits(document: vscode.TextDocument, range: vscode.Range, options: vscode.FormattingOptions): vscode.TextEdit[] {
		const offset = document.offsetAt(range.start);

		return this.format(document, { offset, length: document.offsetAt(range.end) - offset }, options);
	}

	private format(document: vscode.TextDocument, range: OffsetRange | undefined, options: vscode.FormattingOptions): vscode.TextEdit[] {
		const edits = getFormattingEdits(document.getText(), range, {
			tabSize: options.tabSize,
			insertSpaces: options.insertSpaces,
			eol: document.eol === vscode.EndOfLine.CRLF ? '\r\n' : '\n'
		});

		return edits.map(x => vscode.TextEdit.replace(
			new vscode.Range(document.positionAt(x.offset), document.positionAt(x.offset + x.length)),
			x.content));
	}
}

const symbolKinds: Record<JoltSymbolKind, vscode.SymbolKind> = {
	method: vscode.SymbolKind.Function,
	variable: vscode.SymbolKind.Variable,
	object: vscode.SymbolKind.Object,
	array: vscode.SymbolKind.Array,
	string: vscode.SymbolKind.String,
	number: vscode.SymbolKind.Number,
	boolean: vscode.SymbolKind.Boolean,
	null: vscode.SymbolKind.Null
};

class JoltDocumentSymbolProvider implements vscode.DocumentSymbolProvider {
	provideDocumentSymbols(document: vscode.TextDocument): vscode.DocumentSymbol[] {
		const toDocumentSymbol = (symbol: JoltSymbol): vscode.DocumentSymbol => {
			const range = (offset: number, length: number) =>
				new vscode.Range(document.positionAt(offset), document.positionAt(offset + length));

			const documentSymbol = new vscode.DocumentSymbol(
				// VS Code rejects symbols with blank names, which an empty property name would otherwise have.
				symbol.name.trim() ? symbol.name : '""',
				symbol.detail,
				symbolKinds[symbol.kind],
				range(symbol.offset, symbol.length),
				range(symbol.selectionOffset, symbol.selectionLength));

			documentSymbol.children = symbol.children.map(toDocumentSymbol);

			return documentSymbol;
		};

		return getDocumentSymbols(document.getText()).map(toDocumentSymbol);
	}
}

class JoltSemanticTokensProvider implements vscode.DocumentSemanticTokensProvider, vscode.Disposable {
	static readonly legend = new vscode.SemanticTokensLegend([...tokenTypes], [...tokenModifiers]);

	private readonly changed = new vscode.EventEmitter<void>();
	private readonly subscription: vscode.Disposable;

	readonly onDidChangeSemanticTokens = this.changed.event;

	constructor(private readonly methods: CustomMethodsService) {
		// Whether a name is a custom method depends on the methods files, so a change to them can recolor a transformer.
		this.subscription = methods.onDidChange(() => this.changed.fire());
	}

	async provideDocumentSemanticTokens(document: vscode.TextDocument, token: vscode.CancellationToken): Promise<vscode.SemanticTokens | undefined> {
		const methods = await this.methods.getMethodsFor(document);

		if (token.isCancellationRequested) {
			return undefined;
		}

		const builder = new vscode.SemanticTokensBuilder(JoltSemanticTokensProvider.legend);

		for (const semanticToken of getSemanticTokens(document.getText(), methods)) {
			const range = toRange(document, semanticToken);

			// Tokens can't span lines. Jolt expressions are within JSON strings, which can't either, so this is a safeguard.
			if (range.isSingleLine) {
				builder.push(range, semanticToken.type, semanticToken.modifiers);
			}
		}

		return builder.build();
	}

	dispose(): void {
		this.subscription.dispose();
		this.changed.dispose();
	}
}
