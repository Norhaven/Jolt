import * as vscode from 'vscode';
import { showWalkthroughPageCommand } from './walkthroughPages';
import { markWalkthroughProgress } from './walkthroughProgress';
import { createExpressionReader, Extraction, getExtractVariable, getInlineVariable, getPipeRefactorings, getRefactoringOffsets, Refactoring, TextEdit } from './language/refactorings';
import { enableValidation, isValidationEnabled, LanguageServerController, ServerStatus } from './languageServer';

/** How long Try Refactorings waits for the language server to start, which takes a few seconds (longer on a first run). */
const serverStartTimeout = 60000;

/** Renames the variable at a position of a document, once an extracted variable has been added to it. */
export const renameVariableAtCommand = 'jolt.renameVariableAt';

/** Notes that a refactoring was applied, which completes the walkthrough's step about them. */
const didRefactorCommand = 'jolt.didRefactor';

/** Opens a sample transformer to try the refactorings on, with the Refactor menu open on its first one. */
export const tryRefactoringsCommand = 'jolt.tryRefactorings';

/**
 * A transformer with a place to try each refactoring: a nested call to convert to a pipe, a variable to inline, and an
 * expression to extract.
 */
const sampleTransformer = [
	'{',
	'    "@items": "#valueOf($.order.items)",',
	'    "customer": "#toUpperCase(#trim($.customer.name))",',
	'    "itemCount": "#length(@items)",',
	'    "total": "#sum(@items, @x: @x.price * @x.quantity)"',
	'}',
	''
].join('\n');

/**
 * Offers refactorings for transformers: converting a method call between a nested call and a pipe, extracting an
 * expression to a variable, and inlining a variable. Those that can't be applied are only shown, with the reason, when
 * refactorings are asked for (e.g. with the Refactor command), rather than in the light bulb.
 *
 * Expressions are read by the language server, with the tokenizer of the Jolt library in use, so that they're read
 * exactly as Jolt reads them. No refactorings are offered while the server isn't running (e.g. validation is off).
 */
export class JoltRefactoringProvider implements vscode.CodeActionProvider, vscode.Disposable {
	static readonly metadata: vscode.CodeActionProviderMetadata = {
		providedCodeActionKinds: [vscode.CodeActionKind.RefactorRewrite, vscode.CodeActionKind.RefactorExtract, vscode.CodeActionKind.RefactorInline]
	};

	private readonly disposables: vscode.Disposable[] = [];

	constructor(private readonly server: LanguageServerController) {
		this.disposables.push(vscode.commands.registerCommand(renameVariableAtCommand, async (uri: vscode.Uri, position: vscode.Position) => {
			const editor = vscode.window.visibleTextEditors.find(x => x.document.uri.toString() === uri.toString());

			markWalkthroughProgress('refactored');

			if (editor) {
				editor.selection = new vscode.Selection(position, position);
				await vscode.commands.executeCommand('editor.action.rename');
			}
		}),
		vscode.commands.registerCommand(tryRefactoringsCommand, () => this.tryRefactorings()),
		vscode.commands.registerCommand(didRefactorCommand, () => markWalkthroughProgress('refactored')));
	}

	/**
	 * Opens the sample transformer, unsaved, with the cursor on a nested call and the Refactor menu open on it. A short
	 * message (as longer ones are cut off) offers the walkthrough's page, which says where to try the others.
	 */
	private async tryRefactorings(): Promise<void> {
		if (!await this.ensureServer()) {
			return;
		}

		const document = await vscode.workspace.openTextDocument({ language: 'jolt', content: sampleTransformer });
		const call = document.positionAt(sampleTransformer.indexOf('toUpperCase'));
		const editor = await vscode.window.showTextDocument(document, { selection: new vscode.Range(call, call) });

		editor.revealRange(new vscode.Range(call, call));

		// From the walkthrough, the editor doesn't have the focus yet, which the Refactor menu needs to open in it.
		await vscode.commands.executeCommand('workbench.action.focusActiveEditorGroup');
		await vscode.commands.executeCommand('editor.action.refactor');

		const showHow = 'Show How';

		// The command doesn't wait for an answer, which may never come. The page is shown beside the sample, so that it
		// can be followed while trying them.
		void vscode.window.showInformationMessage('This sample has a place to try each refactoring. Press Ctrl+Shift+R to see them.', showHow)
			.then(answer => answer === showHow ? vscode.commands.executeCommand(showWalkthroughPageCommand, 'refactor') : undefined);
	}

	/**
	 * Checks that the language server, which reads expressions for the refactorings, is running, waiting for it while
	 * it starts (e.g. just after VS Code opens), and offering to turn validation on when that's why it isn't.
	 */
	private async ensureServer(): Promise<boolean> {
		if (this.server.status.state === 'disabled' || !isValidationEnabled()) {
			const turnOn = 'Turn On Validation';
			const answer = await vscode.window.showWarningMessage('Refactorings need the Jolt language server, which is off with validation.', turnOn);

			if (answer !== turnOn) {
				return false;
			}

			await enableValidation();
		}

		const status = await this.waitForServer();

		if (status.state !== 'running') {
			void vscode.window.showWarningMessage('Refactorings need the Jolt language server, which couldn\'t be started.');
		}

		return status.state === 'running';
	}

	/** Waits, with a progress notification, for the language server to finish starting (or to stop trying). */
	private waitForServer(): Thenable<ServerStatus> {
		// Turning validation on starts the server once the setting's change is seen, which may not have happened yet.
		if (this.server.status.state === 'running' || this.server.status.state === 'failed') {
			return Promise.resolve(this.server.status);
		}

		return vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'Starting the Jolt language server...' }, () =>
			new Promise<ServerStatus>(resolve => {
				const done = (status: ServerStatus) => {
					subscription.dispose();
					clearTimeout(timer);
					resolve(status);
				};
				const subscription = this.server.onDidChangeStatus(status => {
					if (status.state === 'running' || status.state === 'failed') {
						done(status);
					}
				});
				const timer = setTimeout(() => done(this.server.status), serverStartTimeout);

				// It may have finished between the check above and subscribing.
				if (this.server.status.state === 'running' || this.server.status.state === 'failed') {
					done(this.server.status);
				}
			}));
	}

	dispose(): void {
		this.disposables.forEach(x => x.dispose());
	}

	async provideCodeActions(document: vscode.TextDocument, range: vscode.Range, context: vscode.CodeActionContext, token: vscode.CancellationToken): Promise<vscode.CodeAction[]> {
		const text = document.getText();
		const start = document.offsetAt(range.start);
		const end = document.offsetAt(range.end);
		const results = await this.server.getExpressionTokens(document, getRefactoringOffsets(text, { start, end }), token);

		// The document may have changed while the expressions were read, and their offsets would no longer match it.
		if (!results || token.isCancellationRequested || document.getText() !== text) {
			return [];
		}

		const read = createExpressionReader(results);
		const isAskedFor = context.triggerKind === vscode.CodeActionTriggerKind.Invoke;
		const actions: vscode.CodeAction[] = [];
		const add = (refactoring: Refactoring | undefined, kind: vscode.CodeActionKind) => {
			if (!refactoring || (refactoring.disabled && !isAskedFor) || (context.only && !context.only.contains(kind))) {
				return;
			}

			actions.push(this.toAction(document, refactoring, kind));
		};

		getPipeRefactorings(text, start, read).forEach(x => add(x, vscode.CodeActionKind.RefactorRewrite));

		if (!range.isEmpty) {
			const extraction = getExtractVariable(text, { start, end }, read);

			add(extraction, vscode.CodeActionKind.RefactorExtract);
		}

		add(getInlineVariable(text, start, read), vscode.CodeActionKind.RefactorInline);

		return actions;
	}

	private toAction(document: vscode.TextDocument, refactoring: Refactoring | Extraction, kind: vscode.CodeActionKind): vscode.CodeAction {
		const action = new vscode.CodeAction(refactoring.title, kind);

		if (refactoring.disabled !== undefined) {
			action.disabled = { reason: refactoring.disabled };
			return action;
		}

		action.edit = toWorkspaceEdit(document, refactoring.edits);
		action.command = { title: 'Refactored', command: didRefactorCommand };

		// An extracted variable gets a name to start with, which can be changed straight away.
		if ('referenceOffset' in refactoring && refactoring.referenceOffset !== undefined) {
			const newText = applyEdits(document.getText(), refactoring.edits);

			action.command = {
				title: 'Rename Variable',
				command: renameVariableAtCommand,
				arguments: [document.uri, positionAt(newText, refactoring.referenceOffset)]
			};
		}

		return action;
	}
}

function toWorkspaceEdit(document: vscode.TextDocument, edits: readonly TextEdit[]): vscode.WorkspaceEdit {
	const edit = new vscode.WorkspaceEdit();

	for (const x of edits) {
		edit.replace(document.uri, new vscode.Range(document.positionAt(x.offset), document.positionAt(x.offset + x.length)), x.text);
	}

	return edit;
}

function applyEdits(text: string, edits: readonly TextEdit[]): string {
	return [...edits].sort((a, b) => b.offset - a.offset).reduce((x, edit) => x.slice(0, edit.offset) + edit.text + x.slice(edit.offset + edit.length), text);
}

function positionAt(text: string, offset: number): vscode.Position {
	const before = text.slice(0, offset);
	const lineStart = before.lastIndexOf('\n') + 1;

	return new vscode.Position(before.split('\n').length - 1, offset - lineStart);
}
