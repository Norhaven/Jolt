import * as fs from 'node:fs';
import * as os from 'node:os';
import * as path from 'node:path';
import * as vscode from 'vscode';
import { Diagnostic as ProtocolDiagnostic, LanguageClient, LanguageClientOptions, ServerOptions, State, TransportKind } from 'vscode-languageclient/node';
import { CustomMethodsService } from './customMethodsService';
import { CalledTransformer } from './language/calledTransformers';
import { getQualifiedName } from './language/library';
import { TransformResult } from './language/preview';
import { JoltExpression } from './language/refactorings';

/** Whether the language server is validating transformers, and if not, why. */
export type ServerStatus =
	| { state: 'starting' }
	| { state: 'running' }
	| { state: 'disabled' }
	| { state: 'failed'; message: string };

/** The oldest .NET runtime that the language server runs on (it rolls forward to any later one). */
const dotnetRuntimeVersion = '8.0';

/** The language server's notification describing what the host application provides to a transformer. */
const documentContextNotification = 'jolt/didChangeDocumentContext';

/** The language server's request that runs a transformer against a preview input file. */
const transformRequest = 'jolt/transform';

/** The language server's request that validates a transformer that isn't open, returning its diagnostics. */
const validateRequest = 'jolt/validate';

/** The language server's request that reads the expressions in a transformer's strings with the Jolt library's tokenizer. */
const expressionTokensRequest = 'jolt/expressionTokens';

/** A preview input file to send with a transform request, leaving out its text when the server already has it. */
export interface TransformInput {
	uri: vscode.Uri;
	/** Changes whenever the input file's text does, so that the server can keep the text it was last sent. */
	revision: string;
	text?: string;
}

const enabledSetting = 'jolt.validation.enabled';

/** The setting with another Jolt library for the server to use, such as the version that the application uses. */
export const libraryPathSetting = 'jolt.library.path';

/** The Jolt library that the language server validates and runs transformers with, as it reports when it starts. */
export interface JoltLibraryInfo {
	version?: string;
	path?: string;
	/** Whether it's the library included with the extension, rather than the one in the jolt.library.path setting. */
	isIncluded: boolean;
	/** Why the library in the jolt.library.path setting isn't used, when it isn't. */
	fallbackReason?: string;
}

/** The .NET Install Tool's AcquireErrorConfiguration.DisableErrorPopups. */
const disableErrorPopups = 1;

/**
 * Runs the Jolt language server, which validates transformers with the Jolt library, while validation is enabled.
 * The server needs a .NET runtime, which the .NET Install Tool extension finds or installs.
 */
export class LanguageServerController implements vscode.Disposable {
	private client: LanguageClient | undefined;
	private transition: Promise<void> = Promise.resolve();
	private currentStatus: ServerStatus = isEnabled() ? { state: 'starting' } : { state: 'disabled' };
	private readonly statusChanged = new vscode.EventEmitter<ServerStatus>();
	private readonly clientDisposables: vscode.Disposable[] = [];
	private currentLibrary: JoltLibraryInfo | undefined;

	/**
	 * The server's log, which is kept across restarts so that the reason for a failure can still be seen afterwards.
	 */
	readonly output = vscode.window.createOutputChannel('Jolt Language Server', { log: true });

	readonly onDidChangeStatus = this.statusChanged.event;

	private readonly disposables: vscode.Disposable[] = [this.output, this.statusChanged];

	constructor(private readonly context: vscode.ExtensionContext, private readonly methods: CustomMethodsService) {
		this.disposables.push(vscode.workspace.onDidChangeConfiguration(e => {
			if (e.affectsConfiguration(enabledSetting)) {
				void this.update();
			} else if (e.affectsConfiguration(libraryPathSetting) && isEnabled()) {
				// The library is chosen when the server starts.
				void this.restart();
			}
		}));
	}

	get status(): ServerStatus {
		return this.currentStatus;
	}

	/** The Jolt library that the running server uses, or undefined when it isn't running. */
	get library(): JoltLibraryInfo | undefined {
		return this.currentStatus.state === 'running' ? this.currentLibrary : undefined;
	}

	/**
	 * Starts or stops the server to match the setting. Changes are made one at a time, in the order requested.
	 */
	update(): Promise<void> {
		return this.enqueue(() => isEnabled() ? this.start() : this.stopAndDisable());
	}

	/**
	 * Stops the server, if it is running, and starts it again when validation is enabled.
	 */
	restart(): Promise<void> {
		return this.enqueue(async () => {
			await this.stop();
			await (isEnabled() ? this.start() : this.stopAndDisable());
		});
	}

	/**
	 * Runs a transformer against a preview input file, along with the transformers that its #transformWith calls name,
	 * or returns undefined when the server isn't running. With includeEvaluations, the result has what each expression
	 * evaluated to and how long it took.
	 */
	async transform(transformer: vscode.TextDocument, input: TransformInput, called: readonly CalledTransformer[], token?: vscode.CancellationToken, includeEvaluations = false): Promise<TransformResult | undefined> {
		const client = this.client;

		if (!client || this.currentStatus.state !== 'running') {
			return undefined;
		}

		return client.sendRequest<TransformResult>(transformRequest, {
			transformer: { uri: client.code2ProtocolConverter.asUri(transformer.uri), text: transformer.getText() },
			input: { uri: client.code2ProtocolConverter.asUri(input.uri), revision: input.revision, text: input.text },
			transformers: called.map(x => ({
				name: x.name,
				uri: client.code2ProtocolConverter.asUri(vscode.Uri.parse(x.uri)),
				text: x.text,
				methods: x.methods?.map(toExternalMethod),
				transformers: x.transformers
			})),
			includeEvaluations
		}, token);
	}

	/**
	 * Validates a transformer that isn't open from the given text, or returns undefined when the server isn't running.
	 * Open transformers are validated by the server as they change, and their diagnostics are published for them.
	 */
	async validate(uri: vscode.Uri, text: string, token?: vscode.CancellationToken): Promise<vscode.Diagnostic[] | undefined> {
		const client = this.client;

		if (!client || this.currentStatus.state !== 'running') {
			return undefined;
		}

		const context = await this.methods.getContextFor({ uri });
		const parameters = {
			textDocument: { uri: client.code2ProtocolConverter.asUri(uri) },
			text,
			methods: context?.methods?.map(x => toExternalMethod(getQualifiedName(x))),
			transformers: context?.transformers
		};

		// An undefined token would be sent as a second parameter, making the parameters an array that the server rejects.
		const diagnostics = await (token
			? client.sendRequest<ProtocolDiagnostic[]>(validateRequest, parameters, token)
			: client.sendRequest<ProtocolDiagnostic[]>(validateRequest, parameters));

		return client.protocol2CodeConverter.asDiagnostics(diagnostics);
	}

	/**
	 * Reads the Jolt expressions in the JSON strings at the given offsets of a transformer with the tokenizer of the Jolt
	 * library in use, giving null for an offset that isn't within a string, or returns undefined when the server isn't
	 * running.
	 */
	async getExpressionTokens(document: vscode.TextDocument, offsets: readonly number[], token?: vscode.CancellationToken): Promise<(JoltExpression | null)[] | undefined> {
		const client = this.client;

		if (!client || this.currentStatus.state !== 'running') {
			return undefined;
		}

		const parameters = { textDocument: { uri: client.code2ProtocolConverter.asUri(document.uri) }, text: document.getText(), offsets };

		// An undefined token would be sent as a second parameter, making the parameters an array that the server rejects.
		return token
			? client.sendRequest<(JoltExpression | null)[]>(expressionTokensRequest, parameters, token)
			: client.sendRequest<(JoltExpression | null)[]>(expressionTokensRequest, parameters);
	}

	async stop(): Promise<void> {
		const client = this.client;

		this.client = undefined;
		this.currentLibrary = undefined;
		this.clientDisposables.splice(0).forEach(x => x.dispose());

		if (client) {
			try {
				await client.stop();
			} catch {
				// The server may already have exited.
			}
		}
	}

	dispose(): void {
		// The log is disposed afterwards, as the client may still write to it while stopping.
		void this.stop().finally(() => this.disposables.forEach(x => x.dispose()));
	}

	private enqueue(change: () => Promise<void>): Promise<void> {
		this.transition = this.transition.then(change);

		return this.transition;
	}

	private setStatus(status: ServerStatus): void {
		this.currentStatus = status;
		this.statusChanged.fire(status);
	}

	private async stopAndDisable(): Promise<void> {
		await this.stop();
		this.setStatus({ state: 'disabled' });
	}

	private async start(): Promise<void> {
		if (this.client) {
			return;
		}

		this.setStatus({ state: 'starting' });

		try {
			const serverPath = this.context.asAbsolutePath('server/Jolt.LanguageServer.dll');

			if (!fs.existsSync(serverPath)) {
				throw new Error(`The language server was not found at ${serverPath}. Run "npm run build-server" to build it.`);
			}

			const dotnetPath = await findDotnet(this.context.extension.id);

			if (!dotnetPath) {
				throw new Error(`.NET ${dotnetRuntimeVersion} or later could not be found or installed.`);
			}

			const libraryPath = getLibraryPath();
			const serverOptions: ServerOptions = {
				command: dotnetPath,
				args: [serverPath, ...libraryPath ? ['--jolt-library', libraryPath] : []],
				transport: TransportKind.stdio
			};
			const clientOptions: LanguageClientOptions = {
				documentSelector: [{ language: 'jolt' }],
				// Settings changes are sent to the server under "jolt", in the same shape as the initialization options.
				synchronize: { configurationSection: 'jolt' },
				initializationOptions: { validation: { allowUnsafeMethods: getAllowUnsafeMethods() } },
				outputChannel: this.output,
				middleware: {
					workspace: {
						// A change that stops this client (e.g. to jolt.library.path, which restarts the server with another
						// library, or turning validation off) is also sent to it, which would start it again, fail since it's
						// being replaced, and report that as an error. It isn't needed then, as a new server reads the settings.
						didChangeConfiguration: (sections, next) => this.client === client && client.isRunning() ? next(sections) : Promise.resolve()
					}
				}
			};

			const client = new LanguageClient('jolt', 'Jolt Language Server', serverOptions, clientOptions);

			await client.start();
			this.client = client;
			this.currentLibrary = (client.initializeResult as { joltLibrary?: JoltLibraryInfo } | undefined)?.joltLibrary;

			if (this.currentLibrary?.fallbackReason) {
				void this.offerLibrarySettings(this.currentLibrary.fallbackReason);
			}

			this.clientDisposables.push(
				vscode.workspace.onDidOpenTextDocument(document => void this.sendContext(document)),
				this.methods.onDidChange(() => void this.sendAllContexts()),
				// The client restarts a server that exits unexpectedly, until it has done so too many times.
				client.onDidChangeState(e => {
					if (this.client !== client) {
						return;
					}

					switch (e.newState) {
						case State.Starting:
							this.setStatus({ state: 'starting' });
							break;
						case State.Running:
							this.setStatus({ state: 'running' });
							break;
						case State.Stopped:
							this.setStatus({ state: 'failed', message: 'The language server stopped unexpectedly.' });
							break;
					}
				}));

			this.setStatus({ state: 'running' });

			await this.sendAllContexts();
		} catch (error) {
			const message = error instanceof Error ? error.message : String(error);

			this.output.error(`The language server could not be started: ${message}`);
			this.setStatus({ state: 'failed', message });
			void this.offerActions(`Jolt transformers will not be validated: ${message}`);
		}
	}

	private async offerActions(message: string): Promise<void> {
		const showOutput = 'Show Output';
		const retry = 'Retry';
		const disable = 'Disable Validation';

		switch (await vscode.window.showWarningMessage(message, showOutput, retry, disable)) {
			case showOutput:
				this.output.show();
				break;
			case retry:
				await this.restart();
				break;
			case disable:
				await disableValidation();
				break;
		}
	}

	private async offerLibrarySettings(reason: string): Promise<void> {
		const openSettings = 'Open Settings';

		if (await vscode.window.showWarningMessage(`The Jolt library in the "${libraryPathSetting}" setting isn't used. ${reason}`, openSettings) === openSettings) {
			await vscode.commands.executeCommand('workbench.action.openSettings', libraryPathSetting);
		}
	}

	private async sendAllContexts(): Promise<void> {
		await Promise.all(vscode.workspace.textDocuments.map(x => this.sendContext(x)));
	}

	/**
	 * Tells the server which custom methods and transformers the host application provides to a transformer. When
	 * they are not known (in an untrusted workspace), they are left out so that the server does not report them.
	 */
	private async sendContext(document: vscode.TextDocument): Promise<void> {
		const client = this.client;

		if (!client || document.languageId !== 'jolt') {
			return;
		}

		const context = await this.methods.getContextFor(document);

		await client.sendNotification(documentContextNotification, {
			textDocument: { uri: client.code2ProtocolConverter.asUri(document.uri) },
			methods: context?.methods?.map(x => toExternalMethod(getQualifiedName(x))),
			transformers: context?.transformers
		});
	}
}

function isEnabled(): boolean {
	return vscode.workspace.getConfiguration().get<boolean>(enabledSetting, true);
}

/**
 * Turns validation off where it is set, so that a workspace setting turning it on does not override the change.
 */
export async function disableValidation(): Promise<void> {
	const configuration = vscode.workspace.getConfiguration();
	const target = configuration.inspect<boolean>(enabledSetting)?.workspaceValue !== undefined
		? vscode.ConfigurationTarget.Workspace
		: vscode.ConfigurationTarget.Global;

	await configuration.update(enabledSetting, false, target);
}

/**
 * Turns validation on where it is turned off, so that a workspace setting turning it off does not override the change.
 */
export async function enableValidation(): Promise<void> {
	const configuration = vscode.workspace.getConfiguration();
	const target = configuration.inspect<boolean>(enabledSetting)?.workspaceValue === false
		? vscode.ConfigurationTarget.Workspace
		: vscode.ConfigurationTarget.Global;

	await configuration.update(enabledSetting, true, target);
}

export function isValidationEnabled(): boolean {
	return isEnabled();
}

/**
 * Gets the Jolt library that the jolt.library.path setting gives, as an absolute path, or undefined when it's not set.
 * It may start with ~ or ${workspaceFolder}, and a relative path is relative to the first workspace folder. It's only
 * read from the workspace's settings in a trusted workspace, since the server runs the library's code.
 */
export function getLibraryPath(): string | undefined {
	const inspected = vscode.workspace.getConfiguration().inspect<string>(libraryPathSetting);
	const value = (vscode.workspace.isTrusted
		? inspected?.workspaceFolderValue ?? inspected?.workspaceValue ?? inspected?.globalValue
		: inspected?.globalValue)?.trim();

	if (!value) {
		return undefined;
	}

	const folder = vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
	const expanded = value
		.replace(/^~(?=$|[\\/])/, os.homedir())
		.replace(/\$\{workspaceFolder\}/g, folder ?? '');

	return path.isAbsolute(expanded) || !folder ? expanded : path.join(folder, expanded);
}

function getAllowUnsafeMethods(): boolean {
	return vscode.workspace.getConfiguration().get<boolean>('jolt.validation.allowUnsafeMethods', false);
}

/**
 * Gets the path of a .NET executable that can run the language server: an existing installation when there is a
 * suitable one, and otherwise one that the .NET Install Tool installs for this extension.
 */
async function findDotnet(extensionId: string): Promise<string | undefined> {
	// The .NET Install Tool requires all of these to find a runtime, with the architecture in Node's format (e.g.
	// "x64" or "arm64"). The runtime must match this process's architecture, as it is started from here.
	const acquireContext = { version: dotnetRuntimeVersion, requestingExtensionId: extensionId, mode: 'runtime', architecture: process.arch };

	try {
		// Returns the same result as dotnet.acquire, although versions before 2.2.2 could return the path itself.
		const found = await vscode.commands.executeCommand<string | { dotnetPath: string } | undefined>(
			'dotnet.findPath',
			{
				// Failing to find a runtime isn't an error here, since one is acquired instead, so it shouldn't show one.
				acquireContext: { ...acquireContext, errorConfiguration: disableErrorPopups },
				versionSpecRequirement: 'greater_than_or_equal'
			});
		const foundPath = typeof found === 'string' ? found : found?.dotnetPath;

		if (foundPath) {
			return foundPath;
		}
	} catch {
		// Older versions of the .NET Install Tool do not have dotnet.findPath, so fall back to acquiring a runtime.
	}

	const acquired = await vscode.commands.executeCommand<{ dotnetPath: string } | undefined>('dotnet.acquire', acquireContext);

	return acquired?.dotnetPath;
}

/**
 * Describes a custom method to the language server, given its qualified name (e.g. "acme.reverse"), as its name and
 * the namespace that it's in, when it's in one.
 */
function toExternalMethod(qualifiedName: string): { name: string; namespace?: string } {
	const separator = qualifiedName.lastIndexOf('.');

	return separator > 0
		? { name: qualifiedName.slice(separator + 1), namespace: qualifiedName.slice(0, separator) }
		: { name: qualifiedName };
}
