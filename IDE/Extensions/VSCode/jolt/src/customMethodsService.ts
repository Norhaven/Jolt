import * as path from 'node:path';
import * as vscode from 'vscode';
import { CustomMethodsResolver, MethodsContext, MethodsFile, methodsFileName } from './language/customMethods';
import { LibraryMethod, libraryMethods, SourceLocation } from './language/library';

/** A transformer that the host application registers, as a methods file lists it. */
export interface ListedTransformer {
	name: string;
	/** The transformer's file, when the methods file gives it. */
	file?: vscode.Uri;
	/** The methods file that lists it. */
	methodsFile: vscode.Uri;
	/** Where its name is within the methods file. */
	definition?: SourceLocation;
}

/**
 * Provides the methods available to each transformer: the standard library plus any custom methods from
 * .jolt/methods.json files in the transformer's folder and its parent folders, up to the workspace folder root.
 */
export class CustomMethodsService implements vscode.Disposable {
	private readonly diagnostics = vscode.languages.createDiagnosticCollection('jolt-methods');
	private readonly changed = new vscode.EventEmitter<void>();
	private readonly resolver: CustomMethodsResolver;
	private readonly disposables: vscode.Disposable[] = [this.diagnostics, this.changed];

	/**
	 * Raised when a methods file is created, changed, or deleted, or when the workspace becomes trusted.
	 */
	readonly onDidChange = this.changed.event;

	constructor() {
		const decoder = new TextDecoder();

		this.resolver = new CustomMethodsResolver(
			{
				readFile: async path => {
					try {
						return decoder.decode(await vscode.workspace.fs.readFile(vscode.Uri.parse(path)));
					} catch {
						return undefined;
					}
				}
			},
			new Set(libraryMethods.map(x => x.name)),
			path => vscode.workspace.asRelativePath(vscode.Uri.parse(path)),
			(path, file) => this.publishProblems(vscode.Uri.parse(path), file));

		// Edits only take effect once a methods file is saved, as the watcher reports changes on disk.
		const watcher = vscode.workspace.createFileSystemWatcher(`**/${methodsFileName}`);

		this.disposables.push(
			watcher,
			watcher.onDidCreate(uri => this.refresh(uri)),
			watcher.onDidChange(uri => this.refresh(uri)),
			watcher.onDidDelete(uri => {
				this.resolver.invalidate(uri.toString());
				this.diagnostics.delete(uri);
				this.changed.fire();
			}),
			vscode.workspace.onDidOpenTextDocument(document => this.preload(document)),
			vscode.workspace.onDidGrantWorkspaceTrust(() => {
				vscode.workspace.textDocuments.forEach(x => this.preload(x));
				this.changed.fire();
			}));

		vscode.workspace.textDocuments.forEach(x => this.preload(x));
	}

	/**
	 * Gets the methods available to the given transformer document, standard library methods first.
	 */
	async getMethodsFor(document: vscode.TextDocument): Promise<readonly LibraryMethod[]> {
		// A methods file in an untrusted workspace could come from anyone, so only the standard library is offered.
		if (!vscode.workspace.isTrusted) {
			return libraryMethods;
		}

		const customMethods = await this.resolver.getMethods(getCandidateFiles(document.uri).map(x => x.toString()));

		return customMethods.length > 0 ? [...libraryMethods, ...customMethods] : libraryMethods;
	}

	/**
	 * Gets the custom methods and transformers that the host application provides to the given transformer document,
	 * or undefined when they are not known because the workspace is not trusted.
	 */
	async getContextFor(document: Pick<vscode.TextDocument, 'uri'>): Promise<MethodsContext | undefined> {
		if (!vscode.workspace.isTrusted) {
			return undefined;
		}

		return this.resolver.getContext(getCandidateFiles(document.uri).map(x => x.toString()));
	}

	/**
	 * Gets the transformers that the methods files applying to the given transformer document list, each with the
	 * methods file that lists it and its own file, when that file is given. Nothing is listed in an untrusted workspace.
	 */
	async getTransformersFor(document: Pick<vscode.TextDocument, 'uri'>): Promise<ListedTransformer[]> {
		if (!vscode.workspace.isTrusted) {
			return [];
		}

		const entries = await this.resolver.getTransformerEntries(getCandidateFiles(document.uri).map(x => x.toString()));

		return entries.map(entry => {
			const methodsFile = vscode.Uri.parse(entry.methodsFile);
			// A path is relative to the folder that has the .jolt folder, i.e. the folder that the methods file applies to.
			const file = entry.file === undefined
				? undefined
				: path.isAbsolute(entry.file) ? vscode.Uri.file(entry.file) : vscode.Uri.joinPath(methodsFile, '..', '..', entry.file);

			return { name: entry.name, file, methodsFile, definition: entry.definition };
		});
	}

	/**
	 * Gets the methods files that apply to the given transformer document, closest first, or undefined when they are
	 * not used because the workspace is not trusted.
	 */
	async getMethodsFilesFor(document: vscode.TextDocument): Promise<vscode.Uri[] | undefined> {
		if (!vscode.workspace.isTrusted) {
			return undefined;
		}

		const paths = await this.resolver.getApplicablePaths(getCandidateFiles(document.uri).map(x => x.toString()));

		return paths.map(x => vscode.Uri.parse(x));
	}

	dispose(): void {
		this.disposables.forEach(x => x.dispose());
	}

	private async refresh(uri: vscode.Uri): Promise<void> {
		await this.resolver.refresh(uri.toString());
		this.changed.fire();
	}

	/**
	 * Reads the methods files for a transformer ahead of time, so that they are ready when completions are requested.
	 */
	private preload(document: vscode.TextDocument): void {
		if (document.languageId === 'jolt') {
			void this.getMethodsFor(document);
		}
	}

	private publishProblems(uri: vscode.Uri, file: MethodsFile | undefined): void {
		const problems = file?.problems ?? [];

		this.diagnostics.set(uri, problems.map(problem => {
			const diagnostic = new vscode.Diagnostic(
				new vscode.Range(problem.start.line, problem.start.character, problem.end.line, problem.end.character),
				problem.message,
				problem.severity === 'error' ? vscode.DiagnosticSeverity.Error : vscode.DiagnosticSeverity.Warning);

			diagnostic.source = 'Jolt';

			return diagnostic;
		}));
	}
}

/**
 * Gets the paths where methods files that apply to a document may exist, closest first: the document's folder and
 * each parent folder up to the root of its workspace folder. A document outside of the workspace only uses its own
 * folder, and an unsaved document uses none.
 */
function getCandidateFiles(documentUri: vscode.Uri): vscode.Uri[] {
	if (documentUri.scheme === 'untitled') {
		return [];
	}

	const workspaceRoot = vscode.workspace.getWorkspaceFolder(documentUri)?.uri;
	const candidates: vscode.Uri[] = [];

	for (let folder = vscode.Uri.joinPath(documentUri, '..'); ; ) {
		candidates.push(vscode.Uri.joinPath(folder, methodsFileName));

		const parent = vscode.Uri.joinPath(folder, '..');

		if (!workspaceRoot || folder.toString() === workspaceRoot.toString() || parent.toString() === folder.toString()) {
			return candidates;
		}

		folder = parent;
	}
}
