import * as vscode from 'vscode';
import { CustomMethodsService } from './customMethodsService';
import { getTransformerPrefix, transformerSuffix } from './language/preview';
import { getAllTransformerReferences, getTransformerReferenceAt, TransformerReference } from './language/transformerReferences';

/** Where a transformer named by #transformWith is: its file, or else where a methods file lists it. */
interface TransformerTarget {
	uri: vscode.Uri;
	range: vscode.Range;
	/** Whether it's the transformer's file, rather than its entry in a methods file. */
	isFile: boolean;
}

/**
 * Goes to the transformer that a #transformWith call names, e.g. 'address' in #transformWith($.address, 'address'):
 * the file that a methods file gives for it ({ "name": "address", "path": "address.jolt.json" }), or else the
 * transformers in the workspace named after it (address.jolt.json), closest first. When neither is found, it goes to
 * where a methods file lists the name. The names are also links, and show where they go on hover.
 */
export class TransformerNavigation implements vscode.DefinitionProvider, vscode.DocumentLinkProvider, vscode.HoverProvider, vscode.Disposable {
	private transformers: Promise<vscode.Uri[]> | undefined;
	private readonly disposables: vscode.Disposable[] = [];

	constructor(private readonly methods: CustomMethodsService) {
		const selector: vscode.DocumentSelector = { language: 'jolt' };
		const watcher = vscode.workspace.createFileSystemWatcher(`**/*${transformerSuffix}`, false, true, false);
		const forget = () => {
			this.transformers = undefined;
		};

		this.disposables.push(
			watcher,
			watcher.onDidCreate(forget),
			watcher.onDidDelete(forget),
			vscode.workspace.onDidChangeWorkspaceFolders(forget),
			vscode.languages.registerDefinitionProvider(selector, this),
			vscode.languages.registerDocumentLinkProvider(selector, this),
			vscode.languages.registerHoverProvider(selector, this));
	}

	dispose(): void {
		this.disposables.forEach(x => x.dispose());
	}

	async provideDefinition(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.LocationLink[] | undefined> {
		const reference = getTransformerReferenceAt(document.getText(), document.offsetAt(position));

		if (!reference) {
			return undefined;
		}

		const targets = await this.findTargets(document.uri, reference.name);

		return targets.map(x => ({
			originSelectionRange: toRange(document, reference),
			targetUri: x.uri,
			targetRange: x.range,
			targetSelectionRange: x.range
		}));
	}

	async provideDocumentLinks(document: vscode.TextDocument): Promise<vscode.DocumentLink[]> {
		const references = getAllTransformerReferences(document.getText());
		const links: vscode.DocumentLink[] = [];

		for (const reference of references) {
			// A link goes to one place, so it's only given when there's a single file to go to.
			const files = (await this.findTargets(document.uri, reference.name)).filter(x => x.isFile);

			if (files.length === 1) {
				const link = new vscode.DocumentLink(toRange(document, reference), files[0].uri);

				link.tooltip = `Open ${vscode.workspace.asRelativePath(files[0].uri)}`;
				links.push(link);
			}
		}

		return links;
	}

	async provideHover(document: vscode.TextDocument, position: vscode.Position): Promise<vscode.Hover | undefined> {
		const reference = getTransformerReferenceAt(document.getText(), document.offsetAt(position));

		if (!reference) {
			return undefined;
		}

		const targets = await this.findTargets(document.uri, reference.name);
		const files = targets.filter(x => x.isFile).map(x => `\`${vscode.workspace.asRelativePath(x.uri)}\``);
		const markdown = new vscode.MarkdownString(`**Transformer** \`${reference.name}\`\n\n`);

		if (files.length === 1) {
			markdown.appendMarkdown(`In ${files[0]}`);
		} else if (files.length > 1) {
			markdown.appendMarkdown(`Could be any of ${files.join(', ')}. Give its file in the \`.jolt/methods.json\` file that lists it, e.g. \`{ "name": "${reference.name}", "path": "${reference.name}${transformerSuffix}" }\`.`);
		} else {
			markdown.appendMarkdown(`No file was found for it. Name its file \`${reference.name}${transformerSuffix}\`, or give its path in the \`.jolt/methods.json\` file that lists it.`);
		}

		return new vscode.Hover(markdown, toRange(document, reference));
	}

	/**
	 * Finds the files of the transformer with the given name, for the transformer that refers to it: the file that a
	 * methods file gives for it, or else those named after it, closest first.
	 */
	async findFiles(from: vscode.Uri, name: string): Promise<vscode.Uri[]> {
		return (await this.findTargets(from, name)).filter(x => x.isFile).map(x => x.uri);
	}

	/**
	 * Finds where the transformer with the given name is, for a transformer that refers to it.
	 */
	private async findTargets(from: vscode.Uri, name: string): Promise<TransformerTarget[]> {
		const listed = (await this.methods.getTransformersFor({ uri: from })).find(x => x.name === name);
		const start = new vscode.Range(0, 0, 0, 0);

		if (listed?.file && await exists(listed.file)) {
			return [{ uri: listed.file, range: start, isFile: true }];
		}

		const named = (await this.getTransformers())
			.filter(x => getTransformerPrefix(basename(x))?.toLowerCase() === name.toLowerCase())
			.sort((a, b) => closeness(from, b) - closeness(from, a) || a.path.localeCompare(b.path));

		if (named.length > 0) {
			return named.map(uri => ({ uri, range: start, isFile: true }));
		}

		if (listed?.definition) {
			const { start: from, end } = listed.definition;

			return [{ uri: listed.methodsFile, range: new vscode.Range(from.line, from.character, end.line, end.character), isFile: false }];
		}

		return [];
	}

	private getTransformers(): Promise<vscode.Uri[]> {
		this.transformers ??= Promise.resolve(vscode.workspace.findFiles(`**/*${transformerSuffix}`));

		return this.transformers;
	}
}

function toRange(document: vscode.TextDocument, reference: TransformerReference): vscode.Range {
	return new vscode.Range(document.positionAt(reference.start), document.positionAt(reference.end));
}

/** How many folders two files have in common from the root, so that a transformer nearer to another comes first. */
function closeness(from: vscode.Uri, to: vscode.Uri): number {
	const a = from.path.split('/').slice(0, -1);
	const b = to.path.split('/').slice(0, -1);
	let shared = 0;

	while (shared < a.length && shared < b.length && a[shared].toLowerCase() === b[shared].toLowerCase()) {
		shared++;
	}

	return shared;
}

async function exists(uri: vscode.Uri): Promise<boolean> {
	try {
		await vscode.workspace.fs.stat(uri);
		return true;
	} catch {
		return false;
	}
}

function basename(uri: vscode.Uri): string {
	return uri.path.substring(uri.path.lastIndexOf('/') + 1);
}
