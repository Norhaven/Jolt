import * as vscode from 'vscode';
import { CustomMethodsService } from './customMethodsService';
import { transformerGlob } from './language/preview';
import { FileProblems, formatValidationSummary } from './language/workspaceValidation';
import { enableValidation, isValidationEnabled, LanguageServerController } from './languageServer';

export const validateWorkspaceCommand = 'jolt.validateWorkspace';

const allTransformersSetting = 'jolt.validation.allTransformers';

/** How many transformers are read and validated at once. */
const concurrency = 4;

/** How long to wait after a change before validating again, so that a burst of changes is validated once. */
const changeDelay = 300;

/**
 * Validates the transformers in the workspace that aren't open, which the language server doesn't know about, so that
 * their problems are listed too. Open transformers are validated by the language server as they change.
 *
 * Once the workspace has been validated (by the command, or because the setting is on), the results are kept up to
 * date: transformers are validated again when they change on disk, when they're closed, and when the methods files
 * or settings that they depend on change, until validation is turned off.
 */
export class WorkspaceValidator implements vscode.Disposable {
	private readonly diagnostics = vscode.languages.createDiagnosticCollection('jolt-workspace');
	private readonly pending = new Map<string, NodeJS.Timeout>();
	private readonly disposables: vscode.Disposable[] = [this.diagnostics];
	private isActive = isAllTransformersEnabled();
	private revalidateAllTimer: NodeJS.Timeout | undefined;
	private run: vscode.CancellationTokenSource | undefined;

	constructor(private readonly server: LanguageServerController, methods: CustomMethodsService) {
		const watcher = vscode.workspace.createFileSystemWatcher(transformerGlob);

		this.disposables.push(
			watcher,
			vscode.commands.registerCommand(validateWorkspaceCommand, () => this.validateWorkspaceCommand()),
			watcher.onDidCreate(uri => this.scheduleFile(uri)),
			watcher.onDidChange(uri => this.scheduleFile(uri)),
			watcher.onDidDelete(uri => this.forget(uri)),
			// While a transformer is open, the language server reports its problems instead.
			vscode.workspace.onDidOpenTextDocument(document => {
				if (isTransformer(document)) {
					this.forget(document.uri);
				}
			}),
			vscode.workspace.onDidCloseTextDocument(document => {
				if (isTransformer(document) && document.uri.scheme !== 'untitled') {
					this.scheduleFile(document.uri);
				}
			}),
			methods.onDidChange(() => this.scheduleAll()),
			vscode.workspace.onDidChangeConfiguration(e => {
				if (e.affectsConfiguration(allTransformersSetting)) {
					this.isActive = isAllTransformersEnabled();

					if (this.isActive) {
						void this.validateAll();
					} else {
						this.clear();
					}
				} else if (e.affectsConfiguration('jolt.validation')) {
					this.scheduleAll();
				}
			}),
			server.onDidChangeStatus(status => {
				if (status.state === 'running') {
					// The server has started (or restarted), which may have been waiting to validate the workspace.
					if (this.isActive) {
						void this.validateAll();
					}
				} else if (status.state !== 'starting') {
					// Problems found before validation was turned off (or failed) would otherwise linger.
					this.clear();
				}
			}));
	}

	dispose(): void {
		this.clear();
		this.disposables.forEach(x => x.dispose());
	}

	private async validateWorkspaceCommand(): Promise<void> {
		this.isActive = true;

		if (!await this.waitForServer()) {
			return;
		}

		const summary = await vscode.window.withProgress(
			{ location: vscode.ProgressLocation.Notification, title: 'Validating Jolt transformers', cancellable: true },
			(progress, token) => this.validateAll(progress, token));

		if (summary === undefined) {
			return;
		}

		const showProblems = 'Show Problems';

		// The command finishes once the workspace is validated, rather than when the message is dismissed.
		void vscode.window.showInformationMessage(summary, showProblems).then(answer => {
			if (answer === showProblems) {
				void vscode.commands.executeCommand('workbench.actions.view.problems');
			}
		});
	}

	/**
	 * Waits for the language server to be running, offering to turn validation on when it's off. Returns whether it is.
	 */
	private async waitForServer(): Promise<boolean> {
		if (!isValidationEnabled()) {
			const turnOn = 'Turn On Validation';
			const answer = await vscode.window.showWarningMessage(
				'Jolt transformers can\'t be validated while validation is turned off. Turn on validation?',
				turnOn);

			if (answer !== turnOn) {
				return false;
			}

			await enableValidation();
		}

		if (this.server.status.state === 'starting') {
			await new Promise<void>(resolve => {
				const subscription = this.server.onDidChangeStatus(status => {
					if (status.state !== 'starting') {
						subscription.dispose();
						resolve();
					}
				});
			});
		}

		const status = this.server.status;

		if (status.state === 'failed') {
			const showOutput = 'Show Output';

			if (await vscode.window.showErrorMessage(`Jolt transformers can't be validated: ${status.message}`, showOutput) === showOutput) {
				this.server.output.show();
			}

			return false;
		}

		return status.state === 'running';
	}

	/**
	 * Validates every transformer in the workspace that isn't open, replacing any run that hasn't finished. Returns a
	 * summary of the problems found in all of them (open ones included), or undefined when the run didn't finish.
	 */
	private async validateAll(progress?: vscode.Progress<{ message?: string; increment?: number }>, token?: vscode.CancellationToken): Promise<string | undefined> {
		this.run?.cancel();

		const run = new vscode.CancellationTokenSource();
		const cancellation = token?.onCancellationRequested(() => run.cancel());

		this.run = run;

		try {
			const uris = await vscode.workspace.findFiles(transformerGlob, undefined, undefined, run.token);
			const found = new Set(uris.map(x => x.toString()));

			// Transformers that were deleted or excluded while validation wasn't watching have nothing to report.
			this.diagnostics.forEach(uri => {
				if (!found.has(uri.toString())) {
					this.diagnostics.delete(uri);
				}
			});

			let next = 0;
			let done = 0;

			const worker = async () => {
				while (next < uris.length && !run.token.isCancellationRequested) {
					const uri = uris[next++];

					await this.validateFile(uri, run.token);
					progress?.report({ message: `${++done} of ${uris.length}`, increment: 100 / uris.length });
				}
			};

			await Promise.all(Array.from({ length: Math.min(concurrency, uris.length) }, worker));

			if (run.token.isCancellationRequested) {
				return undefined;
			}

			return formatValidationSummary(uris.map(countProblems));
		} finally {
			cancellation?.dispose();
			run.dispose();

			if (this.run === run) {
				this.run = undefined;
			}
		}
	}

	/**
	 * Validates a transformer from its file, unless it's open, in which case the language server validates it.
	 */
	private async validateFile(uri: vscode.Uri, token?: vscode.CancellationToken): Promise<void> {
		if (isOpen(uri)) {
			this.diagnostics.delete(uri);
			return;
		}

		let text: string;

		try {
			text = new TextDecoder().decode(await vscode.workspace.fs.readFile(uri));
		} catch {
			// The file was deleted, or can't be read, so there's nothing to report for it.
			this.diagnostics.delete(uri);
			return;
		}

		try {
			const diagnostics = await this.server.validate(uri, text, token);

			// The transformer may have been opened while it was being validated, and then the server reports it.
			if (diagnostics && !token?.isCancellationRequested && !isOpen(uri) && this.isActive) {
				this.diagnostics.set(uri, diagnostics);
			}
		} catch (error) {
			if (!token?.isCancellationRequested) {
				this.server.output.warn(`Unable to validate ${vscode.workspace.asRelativePath(uri)}: ${error instanceof Error ? error.message : String(error)}`);
			}
		}
	}

	/**
	 * Validates a transformer again shortly, e.g. after it changes on disk or is closed, while the results are kept.
	 */
	private scheduleFile(uri: vscode.Uri): void {
		if (!this.isActive) {
			return;
		}

		const key = uri.toString();

		clearTimeout(this.pending.get(key));
		this.pending.set(key, setTimeout(() => {
			this.pending.delete(key);
			void this.validateFile(uri);
		}, changeDelay));
	}

	/**
	 * Validates the workspace again shortly, e.g. after a methods file or a setting changes. The delay also lets the
	 * language server receive a settings change before the transformers are validated with it.
	 */
	private scheduleAll(): void {
		if (!this.isActive) {
			return;
		}

		clearTimeout(this.revalidateAllTimer);
		this.revalidateAllTimer = setTimeout(() => void this.validateAll(), changeDelay);
	}

	private forget(uri: vscode.Uri): void {
		const key = uri.toString();

		clearTimeout(this.pending.get(key));
		this.pending.delete(key);
		this.diagnostics.delete(uri);
	}

	private clear(): void {
		this.run?.cancel();
		clearTimeout(this.revalidateAllTimer);
		this.pending.forEach(x => clearTimeout(x));
		this.pending.clear();
		this.diagnostics.clear();
	}
}

function isAllTransformersEnabled(): boolean {
	return vscode.workspace.getConfiguration().get<boolean>(allTransformersSetting, false);
}

function isTransformer(document: vscode.TextDocument): boolean {
	return document.languageId === 'jolt';
}

/** Whether a transformer is open, so that the language server has it and reports its problems. */
function isOpen(uri: vscode.Uri): boolean {
	return vscode.workspace.textDocuments.some(x => isTransformer(x) && x.uri.toString() === uri.toString());
}

function countProblems(uri: vscode.Uri): FileProblems {
	// Open transformers have the language server's diagnostics, and the others have this validator's.
	const diagnostics = vscode.languages.getDiagnostics(uri).filter(x => x.source === 'Jolt');

	return {
		errors: diagnostics.filter(x => x.severity === vscode.DiagnosticSeverity.Error).length,
		warnings: diagnostics.filter(x => x.severity === vscode.DiagnosticSeverity.Warning).length
	};
}
