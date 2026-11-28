import * as os from 'node:os';
import * as path from 'node:path';
import * as vscode from 'vscode';
import { libraryVersion } from './language/library';
import {
	chooseTargetFramework,
	findJoltReferences,
	getComparableVersions,
	hasMajorVersion,
	isSameVersion,
	joltPackageName,
	mayHoldProjects,
	parseVersion,
	projectFileGlob
} from './language/libraryVersion';
import { JoltLibraryInfo, LanguageServerController, libraryPathSetting } from './languageServer';

export const useProjectVersionCommand = 'jolt.useProjectJoltVersion';
export const useIncludedLibraryCommand = 'jolt.useIncludedJoltLibrary';

const checkSetting = 'jolt.library.checkProjectVersion';
/** The workspace state with the mismatched project versions that the user chose not to be told about again. */
const dismissedKey = 'jolt.library.dismissedVersions';
const projectExclude = '**/{node_modules,bin,obj,.git}/**';
const maxProjectFiles = 2000;
const rescanDelay = 500;
/** How often, at most, the projects are looked for again when VS Code's window gets the focus back. */
const focusRescanInterval = 30000;

/** A version of the Jolt package that a project file refers to. */
export interface ProjectReference {
	version: string;
	uri: vscode.Uri;
	offset: number;
}

/** Which Jolt library validates transformers, and how it compares with the versions that the projects use. */
export interface LibraryState {
	/** The version that validation and the preview use: the server's library, or else the included one. */
	validationVersion: string;
	/** The library that the running server reported, if it's running. */
	library?: JoltLibraryInfo;
	/** The plain versions that the projects refer to, in the order found. */
	projectVersions: string[];
	/** The project versions that differ from the validation version. */
	mismatched: string[];
	/** Where each version is referred to. */
	references: ProjectReference[];
}

/**
 * Finds the versions of the Jolt package that the workspace's .NET projects use, so that a difference from the
 * version that transformers are validated with can be pointed out, and the projects' version used instead.
 */
export class JoltLibraryVersions implements vscode.Disposable {
	private readonly changed = new vscode.EventEmitter<void>();
	private readonly disposables: vscode.Disposable[] = [this.changed];
	private references: ProjectReference[] = [];
	private scanTimer: NodeJS.Timeout | undefined;
	private scanned = false;
	private lastScan = 0;
	private notified = new Set<string>();

	readonly onDidChange = this.changed.event;

	constructor(private readonly context: vscode.ExtensionContext, private readonly server: LanguageServerController) {
		const watcher = vscode.workspace.createFileSystemWatcher(projectFileGlob);
		// Project files written straight away in a new folder can be missed by the watcher above (as on Linux, before
		// the folder is watched), so the projects are also looked for again when a folder is created.
		const folderWatcher = vscode.workspace.createFileSystemWatcher('**/*', false, true, true);
		const rescan = () => this.scheduleScan();

		this.disposables.push(
			watcher,
			watcher.onDidCreate(rescan),
			watcher.onDidChange(rescan),
			watcher.onDidDelete(rescan),
			folderWatcher,
			folderWatcher.onDidCreate(uri => void this.rescanIfFolder(uri)),
			// Anything still missed (e.g. while the window was in the background) is found when it's back in focus.
			vscode.window.onDidChangeWindowState(e => {
				if (e.focused && Date.now() - this.lastScan >= focusRescanInterval) {
					this.scheduleScan();
				}
			}),
			vscode.workspace.onDidChangeWorkspaceFolders(rescan),
			vscode.workspace.onDidChangeConfiguration(e => {
				if (e.affectsConfiguration(checkSetting)) {
					this.changed.fire();
				}
			}),
			server.onDidChangeStatus(() => {
				this.changed.fire();
				void this.notifyOfMismatch();
			}),
			vscode.commands.registerCommand(useProjectVersionCommand, (version?: string) => this.useProjectVersion(version)),
			vscode.commands.registerCommand(useIncludedLibraryCommand, () => this.useIncludedLibrary()));

		void this.scan();
	}

	dispose(): void {
		clearTimeout(this.scanTimer);
		this.disposables.forEach(x => x.dispose());
	}

	get state(): LibraryState {
		const library = this.server.library;
		const validationVersion = library?.version ?? libraryVersion;
		const projectVersions = isCheckEnabled() ? getComparableVersions(this.references) : [];

		return {
			validationVersion,
			library,
			projectVersions,
			mismatched: projectVersions.filter(x => !isSameVersion(x, validationVersion)),
			references: this.references
		};
	}

	/** Gets the major version of the included library, which a library for the server must have. */
	static get includedMajor(): number {
		return parseVersion(libraryVersion)?.[0] ?? 0;
	}

	private scheduleScan(): void {
		clearTimeout(this.scanTimer);
		this.scanTimer = setTimeout(() => void this.scan(), rescanDelay);
	}

	private async rescanIfFolder(uri: vscode.Uri): Promise<void> {
		if (!mayHoldProjects(vscode.workspace.asRelativePath(uri, false))) {
			return;
		}

		try {
			if ((await vscode.workspace.fs.stat(uri)).type & vscode.FileType.Directory) {
				this.scheduleScan();
			}
		} catch {
			// It was removed again straight away.
		}
	}

	private async scan(): Promise<void> {
		this.lastScan = Date.now();

		const files = await vscode.workspace.findFiles(projectFileGlob, projectExclude, maxProjectFiles);
		const decoder = new TextDecoder();
		const found = await Promise.all(files.map(async uri => {
			try {
				const text = decoder.decode(await vscode.workspace.fs.readFile(uri));

				return findJoltReferences(path.posix.basename(uri.path), text).map(x => ({ ...x, uri }));
			} catch {
				return [];
			}
		}));

		// Sorted so that the versions are listed in the same order each time.
		this.references = found.flat().sort((a, b) => a.uri.path.localeCompare(b.uri.path) || a.offset - b.offset);
		this.scanned = true;
		this.changed.fire();

		await this.notifyOfMismatch();
	}

	/**
	 * Tells the user, once, when their projects use another Jolt version than the one that transformers are validated
	 * with, offering to use the projects' version when it can be.
	 */
	private async notifyOfMismatch(): Promise<void> {
		if (!this.scanned || this.server.status.state !== 'running') {
			return;
		}

		const state = this.state;
		const key = state.mismatched.join(', ');
		const dismissed = this.context.workspaceState.get<string[]>(dismissedKey, []);

		if (state.mismatched.length === 0 || this.notified.has(key) || dismissed.includes(key)) {
			return;
		}

		this.notified.add(key);

		const single = state.mismatched.length === 1 ? state.mismatched[0] : undefined;
		const usable = single !== undefined && hasMajorVersion(single, JoltLibraryVersions.includedMajor);
		const use = `Use Jolt ${single}`;
		const show = 'Show Project';
		const dontShow = 'Don\'t Show Again';
		const actions = [...usable ? [use] : [], show, dontShow];
		const versions = state.mismatched.map(x => `Jolt ${x}`).join(' and ');
		const explanation = usable
			? 'so what is reported here may differ from what your application does.'
			: `so what is reported here may differ from what your application does. The language server can only use a Jolt ${JoltLibraryVersions.includedMajor}.x library.`;

		const answer = await vscode.window.showWarningMessage(
			`Your projects use ${versions}, but Jolt transformers are validated and previewed with Jolt ${state.validationVersion}, ${explanation}`,
			...actions);

		if (answer === use) {
			await this.useProjectVersion(single);
		} else if (answer === show) {
			await this.showReference(state.mismatched[0]);
		} else if (answer === dontShow) {
			await this.context.workspaceState.update(dismissedKey, [...dismissed, key]);
		}
	}

	/**
	 * Has the language server use the Jolt library of the given version (or the projects' only one) from the NuGet
	 * package cache, by setting jolt.library.path for the workspace.
	 */
	private async useProjectVersion(version?: string): Promise<void> {
		const versions = getComparableVersions(this.references);
		const chosen = version ?? (versions.length === 1 ? versions[0] : await vscode.window.showQuickPick(versions, {
			title: 'Use the Jolt Version of Your Projects',
			placeHolder: versions.length === 0 ? 'No project in the workspace refers to the Jolt package' : 'Choose the version to validate and preview transformers with'
		}));

		if (!chosen) {
			if (versions.length === 0) {
				void vscode.window.showInformationMessage(`No project in the workspace refers to a version of the ${joltPackageName} NuGet package.`);
			}

			return;
		}

		const major = JoltLibraryVersions.includedMajor;

		if (!hasMajorVersion(chosen, major)) {
			void vscode.window.showErrorMessage(`Jolt ${chosen} can't be used to validate transformers, since the Jolt language server is built for Jolt ${major}.x, whose methods and validation differ.`);
			return;
		}

		const library = await findCachedLibrary(chosen);

		if (!library) {
			void vscode.window.showErrorMessage(`Jolt ${chosen} wasn't found in the NuGet package cache (${getPackagesFolder()}). Build or restore your project (e.g. with "dotnet restore") so that it's downloaded, then try again.`);
			return;
		}

		await vscode.workspace.getConfiguration().update(libraryPathSetting, library, vscode.ConfigurationTarget.Workspace);
		void vscode.window.showInformationMessage(`Jolt transformers are now validated and previewed with Jolt ${chosen} from ${library}.`);
	}

	private async useIncludedLibrary(): Promise<void> {
		const configuration = vscode.workspace.getConfiguration();
		const inspected = configuration.inspect<string>(libraryPathSetting);

		// Cleared wherever it's set, so that another level doesn't keep using it.
		await Promise.all([
			inspected?.workspaceFolderValue !== undefined ? configuration.update(libraryPathSetting, undefined, vscode.ConfigurationTarget.WorkspaceFolder) : undefined,
			inspected?.workspaceValue !== undefined ? configuration.update(libraryPathSetting, undefined, vscode.ConfigurationTarget.Workspace) : undefined,
			inspected?.globalValue !== undefined ? configuration.update(libraryPathSetting, undefined, vscode.ConfigurationTarget.Global) : undefined
		]);
	}

	/** Opens the project file that refers to the given version, at the reference. */
	async showReference(version: string): Promise<void> {
		const reference = this.references.find(x => isSameVersion(x.version, version));

		if (reference) {
			const document = await vscode.workspace.openTextDocument(reference.uri);
			const position = document.positionAt(reference.offset);

			await vscode.window.showTextDocument(document, { selection: new vscode.Range(position, position) });
		}
	}
}

function isCheckEnabled(): boolean {
	return vscode.workspace.getConfiguration().get<boolean>(checkSetting, true);
}

/** The NuGet global packages folder, where restored packages are kept. */
function getPackagesFolder(): string {
	return process.env.NUGET_PACKAGES || path.join(os.homedir(), '.nuget', 'packages');
}

/**
 * Finds the Jolt.dll of a version of the Jolt package in the NuGet package cache, for the target framework that the
 * language server can best use.
 */
async function findCachedLibrary(version: string): Promise<string | undefined> {
	// NuGet keeps packages in lowercase folders, e.g. jolt/3.1.0-beta.
	const lib = path.join(getPackagesFolder(), joltPackageName.toLowerCase(), version.trim().toLowerCase(), 'lib');

	try {
		const entries = await vscode.workspace.fs.readDirectory(vscode.Uri.file(lib));
		const framework = chooseTargetFramework(entries.filter(([, type]) => type === vscode.FileType.Directory).map(([name]) => name));

		if (!framework) {
			return undefined;
		}

		const dll = path.join(lib, framework, `${joltPackageName}.dll`);

		await vscode.workspace.fs.stat(vscode.Uri.file(dll));

		return dll;
	} catch {
		return undefined;
	}
}
