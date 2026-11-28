import * as vscode from 'vscode';
import {
	describeValue,
	formatPathName,
	formatValue,
	getMissingPaths,
	getPathCompletionContext,
	getPathReferenceAt,
	getPropertyCompletions,
	InputDocument,
	PathValues,
	readInputDocument,
	resolvePath
} from './language/inputPaths';
import { getInputName, inputFileGlob, inputsRootFolder } from './language/preview';
import { listInputs, PreviewController } from './preview';

const reportMissingSetting = 'jolt.preview.reportMissingPaths';

/** The source of the diagnostics for paths that no input has, which tells them apart from the language server's. */
export const missingPathSource = 'Jolt preview inputs';

/** How long to wait after a change before checking a transformer's paths again. */
const checkDelay = 300;

/** The most input files whose values are shown on hover. */
const maxHoverInputs = 5;

/** A transformer's input documents, with the one that its preview runs against (if any) first. */
interface TransformerInputs {
	documents: InputDocument[];
	current?: string;
}

/**
 * Uses the source documents in a transformer's preview input files to complete the property names of JSON Paths, show
 * the values at a path on hover, and point out paths that none of them have a value at.
 */
export class InputPathsController implements vscode.Disposable {
	private readonly cache = new Map<string, Promise<TransformerInputs>>();
	private readonly diagnostics = vscode.languages.createDiagnosticCollection('jolt-input-paths');
	private readonly timers = new Map<string, NodeJS.Timeout>();
	private readonly disposables: vscode.Disposable[] = [this.diagnostics];

	constructor(private readonly preview: PreviewController) {
		const selector: vscode.DocumentSelector = { language: 'jolt' };
		const watcher = vscode.workspace.createFileSystemWatcher(`**/${inputsRootFolder}/*/${inputFileGlob}`);
		const inputChanged = (uri: vscode.Uri) => {
			if (isInputFile(uri)) {
				this.cache.clear();
				this.scheduleAll();
			}
		};

		this.disposables.push(
			watcher,
			watcher.onDidChange(inputChanged),
			watcher.onDidCreate(inputChanged),
			watcher.onDidDelete(inputChanged),
			vscode.languages.registerCompletionItemProvider(selector, { provideCompletionItems: (d, p) => this.provideCompletions(d, p) }, '.'),
			vscode.languages.registerHoverProvider(selector, { provideHover: (d, p) => this.provideHover(d, p) }),
			vscode.workspace.onDidOpenTextDocument(document => this.schedule(document, 0)),
			vscode.workspace.onDidChangeTextDocument(e => {
				inputChanged(e.document.uri);
				this.schedule(e.document);
			}),
			vscode.workspace.onDidCloseTextDocument(document => this.forget(document.uri)),
			vscode.workspace.onDidChangeConfiguration(e => {
				if (e.affectsConfiguration(reportMissingSetting)) {
					this.scheduleAll();
				}
			}),
			// Choosing another input file puts its values first.
			preview.onDidChangeCodeLenses(() => this.cache.clear()));

		this.scheduleAll();
	}

	dispose(): void {
		this.timers.forEach(x => clearTimeout(x));
		this.disposables.forEach(x => x.dispose());
	}

	private async provideCompletions(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.CompletionItem[] | undefined> {
		const context = getPathCompletionContext(document.getText(), document.offsetAt(position));

		if (!context) {
			return undefined;
		}

		const inputs = await this.getInputs(document.uri);
		const range = new vscode.Range(document.positionAt(context.replaceStart), position);

		return getPropertyCompletions(context.path, inputs.documents).map((property, index) => {
			const item = new vscode.CompletionItem(
				{ label: property.name, description: describeValue(property.example) },
				vscode.CompletionItemKind.Field);
			const example = inputs.documents.find(x => x.name === property.inputs[0])!;

			item.range = range;
			item.insertText = formatPathName(property.name);
			// The range starts at the ".", which is typed before the name.
			item.filterText = `.${property.name}`;
			// Keeps the properties in the order that they're in the input, rather than sorting them alphabetically.
			item.sortText = String(index).padStart(4, '0');
			item.documentation = new vscode.MarkdownString()
				.appendMarkdown(`In ${formatInputNames(property.inputs)}, e.g.:`)
				.appendCodeblock(formatValue(example, property.example), 'json');

			return item;
		});
	}

	private async provideHover(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.Hover | undefined> {
		const found = getPathReferenceAt(document.getText(), document.offsetAt(position));

		if (!found) {
			return undefined;
		}

		const inputs = await this.getInputs(document.uri);

		if (inputs.documents.length === 0) {
			return undefined;
		}

		// Hovering over part of a path shows the value up to that part, e.g. $.order in $.order.country.
		const segmentCount = found.segmentIndex === undefined ? 0 : found.segmentIndex + 1;
		const end = segmentCount === 0 ? found.path.start + 1 : found.path.segments[segmentCount - 1].end;
		const results = resolvePath(found.path, inputs.documents, segmentCount);

		if (results.every(x => x.values === undefined)) {
			return undefined;
		}

		const text = document.getText().slice(found.path.start, end);
		const markdown = new vscode.MarkdownString().appendMarkdown(`**${escapeMarkdown(text)}** in the preview inputs\n\n`);

		for (const result of results.slice(0, maxHoverInputs)) {
			appendValues(markdown, result, result.input.name === inputs.current);
		}

		if (results.length > maxHoverInputs) {
			markdown.appendMarkdown(`\n\n…and ${results.length - maxHoverInputs} more`);
		}

		return new vscode.Hover(markdown, new vscode.Range(document.positionAt(found.path.start), document.positionAt(end)));
	}

	/**
	 * Gets the source documents of a transformer's input files, including unsaved changes to them, with the one that
	 * its preview runs against first.
	 */
	private getInputs(transformerUri: vscode.Uri): Promise<TransformerInputs> {
		const key = transformerUri.toString();
		let inputs = this.cache.get(key);

		if (!inputs) {
			inputs = this.readInputs(transformerUri);
			this.cache.set(key, inputs);
		}

		return inputs;
	}

	private async readInputs(transformerUri: vscode.Uri): Promise<TransformerInputs> {
		if (transformerUri.scheme === 'untitled') {
			return { documents: [] };
		}

		const [uris, currentUri] = await Promise.all([listInputs(transformerUri), this.preview.getCurrentInput(transformerUri)]);
		const documents = (await Promise.all(uris.map(readInput))).filter(x => x !== undefined);
		const current = currentUri && getInputName(basename(currentUri));
		const index = documents.findIndex(x => x.name === current);

		if (index > 0) {
			documents.unshift(...documents.splice(index, 1));
		}

		return { documents, current: index >= 0 ? current : undefined };
	}

	private schedule(document: vscode.TextDocument, delay = checkDelay): void {
		if (document.languageId !== 'jolt') {
			return;
		}

		const key = document.uri.toString();

		clearTimeout(this.timers.get(key));
		this.timers.set(key, setTimeout(() => {
			this.timers.delete(key);
			void this.check(document);
		}, delay));
	}

	private scheduleAll(): void {
		vscode.workspace.textDocuments.forEach(x => this.schedule(x));
	}

	/**
	 * Points out the paths of a transformer that none of its input files have a value at.
	 */
	private async check(document: vscode.TextDocument): Promise<void> {
		if (document.isClosed) {
			return;
		}

		if (!vscode.workspace.getConfiguration('jolt', document).get<boolean>('preview.reportMissingPaths', true)) {
			this.diagnostics.delete(document.uri);
			return;
		}

		const version = document.version;
		const inputs = await this.getInputs(document.uri);

		// The document changed (or closed) while its inputs were read, and another check is scheduled for that.
		if (document.isClosed || document.version !== version) {
			return;
		}

		const text = document.getText();

		this.diagnostics.set(document.uri, getMissingPaths(text, inputs.documents).map(missing => {
			const segment = missing.path.segments[missing.segmentIndex];
			const pathText = text.slice(missing.path.start, segment.end);
			const message = missing.inputs.length === 1
				? `The preview input "${missing.inputs[0]}" has no value at ${pathText}.`
				: `None of the ${missing.inputs.length} preview inputs (${missing.inputs.join(', ')}) have a value at ${pathText}.`;
			const diagnostic = new vscode.Diagnostic(
				new vscode.Range(document.positionAt(segment.start), document.positionAt(missing.path.end)),
				message,
				vscode.DiagnosticSeverity.Information);

			diagnostic.source = missingPathSource;

			return diagnostic;
		}));
	}

	private forget(uri: vscode.Uri): void {
		const key = uri.toString();

		clearTimeout(this.timers.get(key));
		this.timers.delete(key);
		this.diagnostics.delete(uri);
	}
}

async function readInput(uri: vscode.Uri): Promise<InputDocument | undefined> {
	const open = vscode.workspace.textDocuments.find(x => x.uri.toString() === uri.toString());

	try {
		const text = open ? open.getText() : new TextDecoder().decode(await vscode.workspace.fs.readFile(uri));

		return readInputDocument(getInputName(basename(uri)) ?? basename(uri), text);
	} catch {
		// The input file was deleted meanwhile.
		return undefined;
	}
}

function appendValues(markdown: vscode.MarkdownString, result: PathValues, isCurrent: boolean): void {
	const label = `**${escapeMarkdown(result.input.name)}**${isCurrent ? ' (current)' : ''}`;
	const values = result.values;

	if (values === undefined) {
		markdown.appendMarkdown(`${label}: *can't be worked out*\n\n`);
	} else if (values.length === 0) {
		markdown.appendMarkdown(`${label}: *no value*\n\n`);
	} else if (values.length === 1) {
		markdown.appendMarkdown(`${label}: ${describeValue(values[0])}`).appendCodeblock(formatValue(result.input, values[0]), 'json');
	} else {
		// A wildcard, or a loop's source found in each element of an enclosing loop, gives several values.
		const shown = values.map(x => formatValue(result.input, x)).join(',\n');

		markdown.appendMarkdown(`${label}: ${values.length} values`).appendCodeblock(`[\n${shown}\n]`, 'json');
	}
}

function formatInputNames(names: readonly string[]): string {
	const quoted = names.map(x => `"${escapeMarkdown(x)}"`);

	return quoted.length <= 3 ? quoted.join(', ') : `${quoted.slice(0, 3).join(', ')} and ${quoted.length - 3} more`;
}

function escapeMarkdown(text: string): string {
	return text.replace(/[\\`*_{}[\]()#+\-.!|<>]/g, '\\$&');
}

function isInputFile(uri: vscode.Uri): boolean {
	return getInputName(basename(uri)) !== undefined && uri.path.includes(`/${inputsRootFolder}/`);
}

function basename(uri: vscode.Uri): string {
	return uri.path.substring(uri.path.lastIndexOf('/') + 1);
}
