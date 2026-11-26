import * as vscode from 'vscode';
import { CustomMethodsService } from './customMethodsService';
import { libraryVersion } from './language/library';
import { LanguageServerController, libraryPathSetting, ServerStatus } from './languageServer';
import { JoltLibraryVersions, useIncludedLibraryCommand, useProjectVersionCommand } from './libraryVersion';
import { hasMajorVersion } from './language/libraryVersion';

export const restartCommand = 'jolt.restartLanguageServer';
export const showOutputCommand = 'jolt.showLanguageServerOutput';

/**
 * Shows, in the language status area of a transformer's editor, whether transformers are being validated and which
 * .jolt/methods.json files apply to the transformer.
 */
export class JoltStatus implements vscode.Disposable {
	private readonly validation = vscode.languages.createLanguageStatusItem('jolt.validation', { language: 'jolt' });
	private readonly methodsFiles = vscode.languages.createLanguageStatusItem('jolt.methodsFiles', { language: 'jolt' });
	private readonly version = vscode.languages.createLanguageStatusItem('jolt.version', { language: 'jolt' });
	private readonly disposables: vscode.Disposable[] = [this.validation, this.methodsFiles, this.version];
	private methodsFilesUpdate = 0;

	constructor(server: LanguageServerController, private readonly methods: CustomMethodsService, private readonly versions: JoltLibraryVersions) {
		this.validation.name = 'Jolt Validation';
		this.methodsFiles.name = 'Jolt Custom Methods';
		this.version.name = 'Jolt Version';

		this.showVersion();
		this.showValidation(server.status);
		void this.updateMethodsFiles();

		this.disposables.push(
			server.onDidChangeStatus(x => this.showValidation(x)),
			versions.onDidChange(() => this.showVersion()),
			// Also raised when the workspace becomes trusted.
			methods.onDidChange(() => void this.updateMethodsFiles()),
			vscode.window.onDidChangeActiveTextEditor(() => void this.updateMethodsFiles()));
	}

	dispose(): void {
		this.disposables.forEach(x => x.dispose());
	}

	private showValidation(status: ServerStatus): void {
		const item = this.validation;

		item.busy = status.state === 'starting';
		item.severity = status.state === 'failed' ? vscode.LanguageStatusSeverity.Error : vscode.LanguageStatusSeverity.Information;

		switch (status.state) {
			case 'starting':
				item.text = 'Starting Jolt validation';
				item.detail = undefined;
				item.command = { title: 'Show Output', command: showOutputCommand };
				break;
			case 'running':
				item.text = 'Jolt validation';
				item.detail = `Validating with Jolt ${this.versions.state.validationVersion}`;
				item.command = { title: 'Restart', command: restartCommand };
				break;
			case 'disabled':
				item.text = 'Jolt validation off';
				item.detail = undefined;
				item.command = { title: 'Settings', command: 'workbench.action.openSettings', arguments: ['jolt.validation.enabled'] };
				break;
			case 'failed':
				item.text = 'Jolt validation failed';
				item.detail = status.message;
				item.command = { title: 'Show Output', command: showOutputCommand };
				break;
		}
	}

	/**
	 * Shows the Jolt version that transformers are validated with, and points out when the workspace's projects use
	 * another one, since transformers written for another version may use methods that this one doesn't have.
	 */
	private showVersion(): void {
		const item = this.version;
		const state = this.versions.state;
		const library = state.library;
		const usesOther = library !== undefined && !library.isIncluded;

		item.text = `Jolt ${state.validationVersion}`;
		item.severity = vscode.LanguageStatusSeverity.Information;
		item.command = undefined;

		const basis = usesOther
			? `Validating and previewing with ${library.path}. Completions and hover are based on the included Jolt ${libraryVersion}.`
			: 'The Jolt version used for completions, hover, validation, and the preview';

		if (library?.fallbackReason) {
			item.severity = vscode.LanguageStatusSeverity.Warning;
			item.detail = library.fallbackReason;
			item.command = { title: 'Settings', command: 'workbench.action.openSettings', arguments: [libraryPathSetting] };
		} else if (state.mismatched.length > 0) {
			const single = state.mismatched.length === 1 ? state.mismatched[0] : undefined;

			item.severity = vscode.LanguageStatusSeverity.Warning;
			item.text = `Jolt ${state.validationVersion} (projects use ${state.mismatched.join(', ')})`;
			item.detail = `Your projects use another Jolt version, so validation may differ from your application. ${basis}`;
			item.command = single !== undefined && hasMajorVersion(single, JoltLibraryVersions.includedMajor)
				? { title: `Use ${single}`, tooltip: `Validate and preview with Jolt ${single} from the NuGet package cache`, command: useProjectVersionCommand, arguments: [single] }
				: { title: 'Show Project', command: 'vscode.open', arguments: [state.references.find(x => x.version === state.mismatched[0])?.uri] };
		} else {
			item.detail = basis;

			if (usesOther) {
				item.command = { title: 'Use Included', tooltip: `Validate and preview with the included Jolt ${libraryVersion}`, command: useIncludedLibraryCommand };
			}
		}
	}

	private async updateMethodsFiles(): Promise<void> {
		const document = vscode.window.activeTextEditor?.document;

		if (document?.languageId !== 'jolt') {
			return;
		}

		// Finding the files may take a while, during which another editor may become active, so only the latest applies.
		const update = ++this.methodsFilesUpdate;
		const files = await this.methods.getMethodsFilesFor(document);

		if (update !== this.methodsFilesUpdate) {
			return;
		}

		const item = this.methodsFiles;

		if (!files) {
			item.text = 'Custom methods off';
			item.detail = 'Only used in a trusted workspace';
			item.command = { title: 'Manage Trust', command: 'workbench.trust.manage' };
		} else if (files.length === 0) {
			item.text = 'No custom methods';
			item.detail = 'No .jolt/methods.json file applies';
			item.command = undefined;
		} else {
			item.text = files.length === 1 ? '1 methods file' : `${files.length} methods files`;
			item.detail = files.map(x => vscode.workspace.asRelativePath(x)).join(', ');
			item.command = { title: 'Open', tooltip: 'Open the closest methods file', command: 'vscode.open', arguments: [files[0]] };
		}
	}
}
