import * as vscode from 'vscode';
import {
	EvaluationSummary,
	findHoverEvaluations,
	formatHintLabel,
	formatHoverMarkdown,
	getHintEvaluations,
	getIntermediateValuesSetting,
	IntermediateValuesSetting
} from './language/evaluations';

/** The setting that chooses which expressions get inlay hints with their intermediate values. */
export const intermediateValuesSetting = 'preview.intermediateValues';

/** Gets the intermediate values setting for a transformer. */
export function getIntermediateValues(uri?: vscode.Uri): IntermediateValuesSetting {
	return getIntermediateValuesSetting(vscode.workspace.getConfiguration('jolt', uri).get(intermediateValuesSetting));
}

interface DocumentEvaluations {
	/** The version of the document that was run, or undefined when it wasn't open then (so it hasn't changed since). */
	version?: number;
	evaluations: EvaluationSummary[];
}

/**
 * Shows what each expression evaluated to in the preview's latest run, and how long it took, in the transformers that
 * ran: as inlay hints after each expression, and in a hover over it. They're only shown for the text that was run, so
 * they go as soon as a transformer is edited, and come back when the preview runs it again.
 */
export class PreviewEvaluations implements vscode.InlayHintsProvider, vscode.HoverProvider, vscode.Disposable {
	/** Each preview's evaluations, by the preview's URI, and then by the URI of the document they're in. */
	private readonly runs = new Map<string, Map<string, DocumentEvaluations>>();
	private readonly hintsChanged = new vscode.EventEmitter<void>();
	private readonly disposables: vscode.Disposable[] = [this.hintsChanged];

	readonly onDidChangeInlayHints = this.hintsChanged.event;

	constructor() {
		const selector: vscode.DocumentSelector = { language: 'jolt' };

		this.disposables.push(
			vscode.languages.registerInlayHintsProvider(selector, this),
			vscode.languages.registerHoverProvider(selector, this),
			vscode.workspace.onDidChangeTextDocument(e => {
				if (e.contentChanges.length > 0 && this.isShownFor(e.document.uri)) {
					this.markChanged(e.document.uri);
					this.hintsChanged.fire();
				}
			}),
			vscode.workspace.onDidChangeConfiguration(e => {
				if (e.affectsConfiguration(`jolt.${intermediateValuesSetting}`)) {
					this.hintsChanged.fire();
				}
			}));
	}

	/**
	 * Sets the evaluations of a preview's latest run, which are placed in the documents given by their URIs.
	 */
	update(previewUri: vscode.Uri, evaluations: readonly EvaluationSummary[] | undefined): void {
		const byDocument = new Map<string, DocumentEvaluations>();

		for (const evaluation of evaluations ?? []) {
			const uri = vscode.Uri.parse(evaluation.uri).toString();
			let entry = byDocument.get(uri);

			if (!entry) {
				const document = vscode.workspace.textDocuments.find(x => x.uri.toString() === uri);

				entry = { version: document?.version, evaluations: [] };
				byDocument.set(uri, entry);
			}

			entry.evaluations.push(evaluation);
		}

		this.runs.set(previewUri.toString(), byDocument);
		this.hintsChanged.fire();
	}

	/** Stops showing a preview's evaluations, e.g. when it's closed. */
	clear(previewUri: vscode.Uri): void {
		if (this.runs.delete(previewUri.toString())) {
			this.hintsChanged.fire();
		}
	}

	provideInlayHints(document: vscode.TextDocument, range: vscode.Range): vscode.InlayHint[] {
		const setting = getIntermediateValues(document.uri);

		return getHintEvaluations(this.getEvaluations(document), setting)
			.map(x => ({ evaluation: x, position: new vscode.Position(x.range.end.line, x.range.end.character) }))
			.filter(x => range.contains(x.position))
			.map(({ evaluation, position }) => {
				// A whole expression's hint goes after its closing quote, so that it doesn't look like part of the string.
				const after = evaluation.kind === 'expression' ? position.translate(0, 1) : position;
				const hint = new vscode.InlayHint(after, formatHintLabel(evaluation));

				hint.paddingLeft = true;
				hint.tooltip = new vscode.MarkdownString(formatHoverMarkdown(evaluation, document.getText(toRange(evaluation))));

				return hint;
			});
	}

	provideHover(document: vscode.TextDocument, position: vscode.Position): vscode.Hover | undefined {
		if (getIntermediateValues(document.uri) === 'off') {
			return undefined;
		}

		const found = findHoverEvaluations(this.getEvaluations(document), { line: position.line, character: position.character });

		if (found.length === 0) {
			return undefined;
		}

		const markdown = new vscode.MarkdownString(
			['_From the preview\'s latest run_', ...found.map(x => formatHoverMarkdown(x, document.getText(toRange(x))))].join('\n\n---\n\n'));

		return new vscode.Hover(markdown, toRange(found[0]));
	}

	dispose(): void {
		this.runs.clear();
		this.disposables.forEach(x => x.dispose());
	}

	/** Gets the evaluations in a document, from every preview that ran it, when they're for its current text. */
	private getEvaluations(document: vscode.TextDocument): EvaluationSummary[] {
		const uri = document.uri.toString();

		return [...this.runs.values()].flatMap(run => {
			const entry = run.get(uri);

			return entry && (entry.version === undefined || entry.version === document.version) ? entry.evaluations : [];
		});
	}

	/**
	 * Notes that a document has changed since it ran, for those that weren't open when it ran (and so have no version).
	 */
	private markChanged(uri: vscode.Uri): void {
		const key = uri.toString();

		for (const run of this.runs.values()) {
			const entry = run.get(key);

			if (entry && entry.version === undefined) {
				entry.version = -1;
			}
		}
	}

	private isShownFor(uri: vscode.Uri): boolean {
		const key = uri.toString();

		return [...this.runs.values()].some(x => x.has(key));
	}
}

function toRange(evaluation: EvaluationSummary): vscode.Range {
	return new vscode.Range(evaluation.range.start.line, evaluation.range.start.character, evaluation.range.end.line, evaluation.range.end.character);
}
