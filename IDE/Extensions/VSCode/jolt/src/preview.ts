import { parse } from 'jsonc-parser';
import * as vscode from 'vscode';
import { CustomMethodsService } from './customMethodsService';
import { CalledTransformers, findCalledTransformers } from './language/calledTransformers';
import { getQualifiedName } from './language/library';
import {
	compareWithExpected,
	createInputTemplate,
	ExpectedComparison,
	expectedFileGlob,
	ExpectedLensState,
	expectedSuffix,
	getCalledCustomMethods,
	getExpectedFileName,
	getInputName,
	getPreviewLenses,
	getTransformerPrefix,
	inputFileGlob,
	inputsRootFolder,
	isExpectedFileName,
	normalizeInputName,
	PreviewState,
	previewLensLine,
	renderPreview,
	TransformResult,
	transformerFileDescription,
	transformerGlob,
	validateInputName
} from './language/preview';
import { getSlowest, SlowExpression } from './language/evaluations';
import { enableValidation, isValidationEnabled, LanguageServerController } from './languageServer';
import { getNewFileSuffixesFor } from './newFiles';
import { getIntermediateValues, intermediateValuesSetting, PreviewEvaluations } from './previewEvaluations';
import { TransformerNavigation } from './transformerNavigation';
import { markWalkthroughProgress } from './walkthroughProgress';

export const previewScheme = 'jolt-preview';
export const openPreviewCommand = 'jolt.openPreview';
export const choosePreviewInputCommand = 'jolt.choosePreviewInput';
export const openPreviewInputCommand = 'jolt.openPreviewInput';
export const newPreviewInputCommand = 'jolt.newPreviewInput';
export const saveExpectedOutputCommand = 'jolt.saveExpectedOutput';
export const compareWithExpectedOutputCommand = 'jolt.compareWithExpectedOutput';
export const openExpectedOutputCommand = 'jolt.openExpectedOutput';

/** The scheme of the documents holding just a preview's output, which is compared with the expected output. */
const outputScheme = 'jolt-preview-output';

/** The workspace state holding the input file last chosen for each transformer, by the transformer's URI. */
const chosenInputsKey = 'jolt.preview.chosenInputs';

/** The workspace state holding the URI of the transformer last previewed, e.g. one that New Transformer created. */
const lastPreviewedKey = 'jolt.preview.lastTransformer';

/** Creates a transformer (see newTransformer.ts, which uses this file's commands). */
const newTransformerCommand = 'jolt.newTransformer';

/** Folders that hold copies of files or dependencies, rather than the workspace's own transformers. */
const excludedFolders = '**/{node_modules,bin,obj,.git}/**';

/** How long to wait after a change before running the transformer again, so that it isn't run on every keystroke. */
const runDelay = 300;

interface PreviewSession {
	readonly transformerUri: vscode.Uri;
	readonly previewUri: vscode.Uri;
	inputUri?: vscode.Uri;
	content: string;
	/** The output of the last successful run with the current input file. */
	lastOutput?: string;
	/** What the preview last showed, which is shown again when the expected output changes. */
	state?: PreviewState;
	/** The text of the current input file's expected output, or undefined when it has none. */
	expectedText?: string;
	/** Tells the lenses apart that depend on the expected output, so that they're only refreshed when they change. */
	expectedLensKey?: string;
	/** The transformers that the last run also ran for #transformWith calls, by URI, so that it runs again as they change. */
	calledUris?: Set<string>;
	/** Whether the transformer's #transformWith calls name any transformers, whose files may be created or deleted. */
	callsTransformers?: boolean;
	/** The expressions that took the most time of their own in the latest run, which the preview lists. */
	slowest?: SlowExpression[];
	timer?: ReturnType<typeof setTimeout>;
	run?: vscode.CancellationTokenSource;
}

/**
 * Shows the output of a transformer run against a preview input file in a read-only document beside it, and runs it
 * again whenever either of them changes. A transformer's input files are kept in a .jolt folder next to it, in a
 * folder named after it, e.g. .jolt/orders/multi-item-order.input.json for orders.jolt.json. Code lenses at the top of
 * the preview switch to another input file or create a new one.
 */
export class PreviewController implements vscode.TextDocumentContentProvider, vscode.CodeLensProvider, vscode.Disposable {
	private readonly sessions = new Map<string, PreviewSession>();
	private readonly changed = new vscode.EventEmitter<vscode.Uri>();
	private readonly lensesChanged = new vscode.EventEmitter<void>();
	private readonly outputChanged = new vscode.EventEmitter<vscode.Uri>();
	/** The revision of each input file that the language server was last sent, by the input file's URI. */
	private readonly sentRevisions = new Map<string, string>();
	/** Tells documents apart when one is closed and opened again, which starts its version over. */
	private readonly documentIds = new WeakMap<vscode.TextDocument, number>();
	private nextDocumentId = 1;
	/** Shows what each expression evaluated to in the latest runs, in the transformers that ran. */
	private readonly evaluations = new PreviewEvaluations();
	private readonly disposables: vscode.Disposable[] = [this.changed, this.lensesChanged, this.evaluations];

	readonly onDidChange = this.changed.event;
	readonly onDidChangeCodeLenses = this.lensesChanged.event;

	constructor(
		private readonly context: vscode.ExtensionContext,
		private readonly server: LanguageServerController,
		private readonly methods: CustomMethodsService,
		private readonly navigation: TransformerNavigation) {

		const transformerWatcher = vscode.workspace.createFileSystemWatcher(transformerGlob);
		const watcher = vscode.workspace.createFileSystemWatcher(`**/${inputsRootFolder}/*/${inputFileGlob}`);
		const expectedWatcher = vscode.workspace.createFileSystemWatcher(`**/${inputsRootFolder}/*/${expectedFileGlob}`);

		this.disposables.push(
			this.outputChanged,
			vscode.workspace.registerTextDocumentContentProvider(previewScheme, this),
			vscode.workspace.registerTextDocumentContentProvider(outputScheme, {
				onDidChange: this.outputChanged.event,
				provideTextDocumentContent: uri => this.findSession(uri)?.lastOutput ?? ''
			}),
			vscode.languages.registerCodeLensProvider({ scheme: previewScheme }, this),
			vscode.commands.registerCommand(openPreviewCommand, (uri?: vscode.Uri) => this.openPreview(uri)),
			vscode.commands.registerCommand(choosePreviewInputCommand, (uri?: vscode.Uri) => this.chooseInput(uri)),
			vscode.commands.registerCommand(openPreviewInputCommand, (uri?: vscode.Uri) => this.openInput(uri)),
			vscode.commands.registerCommand(newPreviewInputCommand, (uri?: vscode.Uri) => this.newInput(uri)),
			vscode.commands.registerCommand(saveExpectedOutputCommand, (uri?: vscode.Uri) => this.saveExpected(uri)),
			vscode.commands.registerCommand(compareWithExpectedOutputCommand, (uri?: vscode.Uri) => this.compareWithExpected(uri)),
			vscode.commands.registerCommand(openExpectedOutputCommand, (uri?: vscode.Uri) => this.openExpected(uri)),
			vscode.workspace.onDidChangeTextDocument(e => {
				this.scheduleFor(e.document.uri);
				this.expectedChanged(e.document.uri);
			}),
			expectedWatcher,
			expectedWatcher.onDidChange(uri => this.expectedChanged(uri)),
			expectedWatcher.onDidCreate(uri => this.expectedChanged(uri)),
			expectedWatcher.onDidDelete(uri => this.expectedChanged(uri)),
			vscode.workspace.onDidCloseTextDocument(document => this.closeSession(document.uri)),
			vscode.workspace.onDidRenameFiles(e => void this.moveInputs(e.files)),
			watcher,
			// Edits in an editor are seen as they're made, and changes to an input file that isn't open when it's saved.
			watcher.onDidChange(uri => this.scheduleFor(uri)),
			watcher.onDidCreate(uri => {
				this.scheduleFor(uri);
				this.lensesChanged.fire();
			}),
			watcher.onDidDelete(uri => {
				this.inputDeleted(uri);
				this.lensesChanged.fire();
			}),
			// The transformers that #transformWith calls are run too, and may be changed on disk, created, or deleted.
			transformerWatcher,
			transformerWatcher.onDidChange(uri => this.scheduleFor(uri)),
			transformerWatcher.onDidCreate(() => this.scheduleCallers()),
			transformerWatcher.onDidDelete(() => this.scheduleCallers()),
			this.server.onDidChangeStatus(() => this.scheduleAll(0)),
			this.methods.onDidChange(() => this.scheduleAll(0)),
			// The intermediate values are only asked for while they're shown, so the previews run again to get them.
			vscode.workspace.onDidChangeConfiguration(e => {
				if (e.affectsConfiguration(`jolt.${intermediateValuesSetting}`)) {
					this.scheduleAll(0);
				}
			}));
	}

	provideTextDocumentContent(uri: vscode.Uri): string {
		return this.getSession(uri)?.content ?? '';
	}

	async provideCodeLenses(document: vscode.TextDocument): Promise<vscode.CodeLens[]> {
		const session = this.sessions.get(document.uri.toString());

		if (!session?.inputUri) {
			return [];
		}

		const inputs = await listInputs(session.transformerUri);
		const commands = {
			choose: choosePreviewInputCommand,
			open: openPreviewInputCommand,
			create: newPreviewInputCommand,
			saveExpected: saveExpectedOutputCommand,
			compareExpected: compareWithExpectedOutputCommand,
			openExpected: openExpectedOutputCommand
		};
		const top = new vscode.Range(previewLensLine, 0, previewLensLine, 0);

		return getPreviewLenses(getInputName(basename(session.inputUri)), inputs.length, getExpectedLensState(session)).map(x =>
			new vscode.CodeLens(top, { title: x.title, tooltip: x.tooltip, command: commands[x.action], arguments: [session.previewUri] }));
	}

	dispose(): void {
		for (const session of this.sessions.values()) {
			this.stopSession(session);
		}

		this.sessions.clear();
		this.disposables.forEach(x => x.dispose());
	}

	private async openPreview(uri?: vscode.Uri): Promise<void> {
		// Without a transformer in the current editor (e.g. from the walkthrough), one is chosen instead.
		const transformerUri = this.getTransformerUri(uri) ?? (uri ? undefined : await this.chooseTransformer());

		if (!transformerUri) {
			if (uri) {
				void vscode.window.showErrorMessage(`Only a Jolt transformer (a ${transformerFileDescription} file) can be previewed.`);
			}

			return;
		}

		void this.context.workspaceState.update(lastPreviewedKey, transformerUri.toString());

		const transformer = await vscode.workspace.openTextDocument(transformerUri);

		if (isTestDocument(transformer.getText())) {
			void vscode.window.showInformationMessage('Jolt test files contain a transformer in each test, so they can\'t be previewed.');
			return;
		}

		const previewUri = getPreviewUri(transformerUri);
		const session = this.getSession(previewUri)!;

		session.inputUri ??= await this.getChosenInput(transformerUri) ?? await this.pickFirstInput(session);

		if (session.inputUri) {
			this.rememberInput(session);
		}

		this.render(session, { kind: 'running' });

		const document = await vscode.workspace.openTextDocument(previewUri);

		await vscode.window.showTextDocument(document, { viewColumn: vscode.ViewColumn.Beside, preview: false, preserveFocus: true });
		markWalkthroughProgress('openedPreview');

		this.schedule(session, 0);

		if (!isValidationEnabled()) {
			await this.offerToEnableValidation();
		}
	}

	private async chooseInput(uri?: vscode.Uri): Promise<void> {
		const transformerUri = this.getTransformerUri(uri);

		if (!transformerUri) {
			void vscode.window.showErrorMessage(`Open a Jolt transformer (a ${transformerFileDescription} file) or its preview to choose an input for it.`);
			return;
		}

		const session = this.sessions.get(getPreviewUri(transformerUri).toString());
		const current = session?.inputUri ?? await this.getChosenInput(transformerUri);
		const inputs = await listInputs(transformerUri);
		const create: vscode.QuickPickItem = { label: '$(add) New Input File...', alwaysShow: true };
		const items: (vscode.QuickPickItem & { uri?: vscode.Uri })[] = [
			...inputs.map(x => ({
				label: getInputName(basename(x))!,
				description: x.toString() === current?.toString() ? 'current' : undefined,
				detail: vscode.workspace.asRelativePath(x),
				uri: x
			})),
			{ label: '', kind: vscode.QuickPickItemKind.Separator },
			create
		];

		const picked = await vscode.window.showQuickPick(items, {
			title: `Preview Input for ${basename(transformerUri)}`,
			placeHolder: inputs.length > 0 ? 'Choose the input file to run the transformer against' : 'This transformer has no input files yet'
		});

		const inputUri = picked === create ? await this.createInput(transformerUri) : picked?.uri;

		if (inputUri) {
			await this.previewWith(transformerUri, inputUri);
		}
	}

	/**
	 * Runs a transformer's open preview against an input file, or opens its preview with that input file.
	 */
	private async previewWith(transformerUri: vscode.Uri, inputUri: vscode.Uri): Promise<void> {
		const session = this.sessions.get(getPreviewUri(transformerUri).toString());

		if (session) {
			this.useInput(session, inputUri);
		} else {
			await this.context.workspaceState.update(chosenInputsKey, { ...this.getChosenInputs(), [transformerUri.toString()]: inputUri.toString() });
			await this.openPreview(transformerUri);
		}
	}

	private async openInput(uri?: vscode.Uri): Promise<void> {
		const transformerUri = this.getTransformerUri(uri);
		const inputUri = transformerUri && (this.sessions.get(getPreviewUri(transformerUri).toString())?.inputUri ?? await this.getChosenInput(transformerUri));

		if (inputUri) {
			await vscode.window.showTextDocument(inputUri, { preview: false });
		} else {
			await this.chooseInput(uri);
		}
	}

	private async newInput(uri?: vscode.Uri): Promise<void> {
		const transformerUri = this.getTransformerUri(uri);

		if (!transformerUri) {
			void vscode.window.showErrorMessage(`Open a Jolt transformer (a ${transformerFileDescription} file) or its preview to create an input for it.`);
			return;
		}

		const inputUri = await this.createInput(transformerUri);

		if (inputUri) {
			await this.previewWith(transformerUri, inputUri);
		}
	}

	/**
	 * Asks for the name of a new input file for a transformer and creates it, along with its folder, with a mock to
	 * fill in for each custom method that the transformer calls. Returns the new file, or undefined if cancelled.
	 */
	private async createInput(transformerUri: vscode.Uri): Promise<vscode.Uri | undefined> {
		const folder = getInputsFolder(transformerUri);
		const existingNames = (await listInputs(transformerUri)).map(x => getInputName(basename(x))!);
		const typed = await vscode.window.showInputBox({
			title: `New Preview Input for ${basename(transformerUri)}`,
			prompt: `Name the input file, which is created in ${inputsRootFolder}/${getTransformerPrefix(basename(transformerUri))}/ next to the transformer.`,
			placeHolder: 'e.g. multi-item-order',
			validateInput: value => validateInputName(value, existingNames)
		});

		if (typed === undefined) {
			return undefined;
		}

		const inputUri = vscode.Uri.joinPath(folder, normalizeInputName(typed) + getNewFileSuffixesFor(transformerUri).input);
		const transformer = await vscode.workspace.openTextDocument(transformerUri);
		// Mocks are named by the custom methods' qualified names (e.g. "acme.reverse"), however the calls name them.
		const customMethods = (await this.methods.getContextFor(transformer))?.methods?.map(getQualifiedName) ?? [];
		const mocked = getCalledCustomMethods(transformer.getText(), customMethods);

		// The transformers that #transformWith calls run with this input file too, so their custom methods are mocked in it.
		for (const called of (await this.findCalledTransformers(transformer)).transformers) {
			mocked.push(...getCalledCustomMethods(called.text, called.methods ?? []).filter(x => !mocked.includes(x)));
		}

		const template = createInputTemplate(mocked);

		await vscode.workspace.fs.createDirectory(folder);
		await vscode.workspace.fs.writeFile(inputUri, new TextEncoder().encode(template.text));

		const document = await vscode.workspace.openTextDocument(inputUri);
		const position = document.positionAt(template.inputOffset);

		await vscode.window.showTextDocument(document, { preview: false, selection: new vscode.Range(position, position) });

		return inputUri;
	}

	/**
	 * Picks the input file to start a transformer's preview with: the first of its input files (the preview's lenses
	 * switch to another), or a new one when it has none.
	 */
	/**
	 * Finds the transformers that a transformer's #transformWith calls name, as Go to Definition does, to run with it.
	 */
	private findCalledTransformers(transformer: vscode.TextDocument): Promise<CalledTransformers> {
		return findCalledTransformers(transformer.uri.toString(), transformer.getText(), {
			findFiles: async (from, name) => (await this.navigation.findFiles(vscode.Uri.parse(from), name)).map(x => x.toString()),
			readText: uri => readTransformer(vscode.Uri.parse(uri)),
			getContext: async uri => {
				const context = await this.methods.getContextFor({ uri: vscode.Uri.parse(uri) });

				return context && { methods: context.methods?.map(getQualifiedName), transformers: context.transformers };
			},
			describe: uri => vscode.workspace.asRelativePath(vscode.Uri.parse(uri))
		});
	}

	private async pickFirstInput(session: PreviewSession): Promise<vscode.Uri | undefined> {
		const inputs = await listInputs(session.transformerUri);

		if (inputs.length > 0) {
			return inputs[0];
		}

		const create = 'Create Input File';
		const answer = await vscode.window.showInformationMessage(
			`${basename(session.transformerUri)} has no preview input files yet. Create one with the source document to run it against?`,
			create);

		return answer === create ? this.createInput(session.transformerUri) : undefined;
	}

	private useInput(session: PreviewSession, inputUri: vscode.Uri | undefined): void {
		session.inputUri = inputUri;
		session.lastOutput = undefined;
		// The run loads the new input file's expected output before it shows its output.
		session.expectedText = undefined;

		this.rememberInput(session);
		this.render(session, inputUri ? { kind: 'running' } : { kind: 'noInput' });
		this.schedule(session, 0);
		this.lensesChanged.fire();
	}

	private async offerToEnableValidation(): Promise<void> {
		const turnOn = 'Turn On Validation';
		const answer = await vscode.window.showWarningMessage(
			'The Jolt preview won\'t work while validation is turned off, since it runs transformers with the language server that validation uses. Turn on validation?',
			turnOn);

		if (answer === turnOn) {
			await enableValidation();
		}
	}

	/**
	 * Gets the transformer that a command applies to: the given transformer or preview document, or else the active one.
	 */
	/**
	 * Chooses the transformer to preview when the current editor isn't one: the only transformer shown in an editor,
	 * or else the one picked from the workspace's transformers, starting with the one last previewed (such as the one
	 * New Transformer created) and those open in tabs. Offers to create one when there are none.
	 */
	private async chooseTransformer(): Promise<vscode.Uri | undefined> {
		const isTransformer = (uri: vscode.Uri) => uri.scheme !== previewScheme && getTransformerPrefix(basename(uri)) !== undefined;
		const visible = unique(vscode.window.visibleTextEditors.map(x => x.document.uri).filter(isTransformer));

		if (visible.length === 1) {
			return visible[0];
		}

		const last = this.context.workspaceState.get<string>(lastPreviewedKey);
		const tabs = vscode.window.tabGroups.all
			.flatMap(group => group.tabs)
			.map(tab => tab.input instanceof vscode.TabInputText ? tab.input.uri : undefined)
			.filter((x): x is vscode.Uri => x !== undefined && isTransformer(x));
		const found = (await vscode.workspace.findFiles(transformerGlob, excludedFolders))
			.sort((a, b) => a.path.localeCompare(b.path));
		const existing = new Set(found.map(x => x.toString()));
		const lastUri = last && existing.has(last) ? vscode.Uri.parse(last) : undefined;
		const open = new Set([...visible, ...tabs].map(x => x.toString()));
		const candidates = unique([...(lastUri ? [lastUri] : []), ...visible, ...tabs, ...found]);

		if (candidates.length === 0) {
			const create = 'New Transformer';
			const answer = await vscode.window.showInformationMessage(`There are no Jolt transformers (${transformerFileDescription} files) in the workspace to preview yet.`, create);

			if (answer === create) {
				await vscode.commands.executeCommand(newTransformerCommand);
			}

			return undefined;
		}

		if (candidates.length === 1) {
			return candidates[0];
		}

		const picked = await vscode.window.showQuickPick(candidates.map(uri => ({
			label: basename(uri),
			description: vscode.workspace.asRelativePath(vscode.Uri.joinPath(uri, '..')),
			detail: uri.toString() === lastUri?.toString() ? '$(history) Last previewed' : open.has(uri.toString()) ? '$(file) Open' : undefined,
			uri
		})), {
			title: 'Open Preview',
			placeHolder: 'Choose the transformer to preview',
			matchOnDescription: true,
			// The walkthrough moves on to its next step when its button runs the command, which would otherwise close this.
			ignoreFocusOut: true
		});

		return picked?.uri;
	}

	private getTransformerUri(uri: vscode.Uri | undefined): vscode.Uri | undefined {
		const candidate = uri ?? vscode.window.activeTextEditor?.document.uri;

		if (!candidate) {
			return undefined;
		}

		if (candidate.scheme === previewScheme) {
			return getTransformerUriOf(candidate);
		}

		return getTransformerPrefix(basename(candidate)) ? candidate : undefined;
	}

	/**
	 * Gets the session for a preview document, starting one if needed (e.g. when a preview is restored on startup).
	 */
	private getSession(previewUri: vscode.Uri): PreviewSession | undefined {
		const key = previewUri.toString();
		const existing = this.sessions.get(key);

		if (existing) {
			return existing;
		}

		const transformerUri = getTransformerUriOf(previewUri);

		if (!transformerUri) {
			return undefined;
		}

		const session: PreviewSession = { transformerUri, previewUri, content: renderPreview({ state: { kind: 'running' } }) };

		this.sessions.set(key, session);

		void this.getChosenInput(transformerUri).then(inputUri => {
			session.inputUri ??= inputUri;
			this.schedule(session, 0);
			this.lensesChanged.fire();
		});

		return session;
	}

	private closeSession(uri: vscode.Uri): void {
		if (uri.scheme !== previewScheme) {
			return;
		}

		const session = this.sessions.get(uri.toString());

		if (session) {
			this.stopSession(session);
			this.sessions.delete(uri.toString());
			this.evaluations.clear(session.previewUri);
		}
	}

	private stopSession(session: PreviewSession): void {
		clearTimeout(session.timer);
		session.run?.cancel();
		session.run?.dispose();
	}

	private scheduleFor(uri: vscode.Uri): void {
		if (uri.scheme === previewScheme) {
			return;
		}

		const key = uri.toString();

		for (const session of this.sessions.values()) {
			if (session.transformerUri.toString() === key || session.inputUri?.toString() === key || session.calledUris?.has(key)) {
				this.schedule(session);
			}
		}
	}

	private scheduleCallers(): void {
		for (const session of this.sessions.values()) {
			if (session.callsTransformers) {
				this.schedule(session);
			}
		}
	}

	private scheduleAll(delay: number): void {
		for (const session of this.sessions.values()) {
			this.schedule(session, delay);
		}
	}

	private schedule(session: PreviewSession, delay = runDelay): void {
		clearTimeout(session.timer);
		session.timer = setTimeout(() => void this.run(session), delay);
	}

	private async run(session: PreviewSession): Promise<void> {
		session.run?.cancel();
		session.run?.dispose();

		const cancellation = new vscode.CancellationTokenSource();
		const status = this.server.status;

		session.run = cancellation;

		if (!session.inputUri) {
			this.render(session, { kind: 'noInput' });
			return;
		}

		switch (status.state) {
			case 'disabled':
				this.render(session, { kind: 'validationDisabled' });
				return;
			case 'starting':
				this.render(session, { kind: 'serverStarting' });
				return;
			case 'failed':
				this.render(session, { kind: 'serverFailed', message: status.message });
				return;
		}

		try {
			const transformer = await vscode.workspace.openTextDocument(session.transformerUri);
			const input = await vscode.workspace.openTextDocument(session.inputUri);
			const inputKey = input.uri.toString();
			const revision = `${this.getDocumentId(input)}:${input.version}`;
			const called = await this.findCalledTransformers(transformer);

			if (cancellation.token.isCancellationRequested) {
				return;
			}

			session.calledUris = new Set(called.transformers.map(x => x.uri));
			session.callsTransformers = called.transformers.length > 0 || called.warnings.length > 0;

			const includeEvaluations = getIntermediateValues(session.transformerUri) !== 'off';
			const send = (text?: string) => this.server.transform(transformer, { uri: input.uri, revision, text }, called.transformers, cancellation.token, includeEvaluations);

			// The input file may be large, so its text is only sent when the server doesn't already have this revision.
			let result = await send(this.sentRevisions.get(inputKey) === revision ? undefined : input.getText());

			if (result?.outcome === 'inputRequired') {
				result = await send(input.getText());
			}

			if (cancellation.token.isCancellationRequested) {
				return;
			}

			if (!result) {
				// The server stopped while running, and a change in its status runs the transformer again.
				return;
			}

			this.sentRevisions.set(inputKey, revision);

			if (called.warnings.length > 0) {
				result = { ...result, warnings: [...called.warnings, ...(result.warnings ?? [])] };
			}

			if (result.outcome === 'success') {
				session.lastOutput = result.output ?? 'null';
				session.expectedText = await readExpected(session.inputUri);

				if (cancellation.token.isCancellationRequested) {
					return;
				}

				this.outputChanged.fire(getOutputUri(session.transformerUri, session.inputUri));
			}

			this.evaluations.update(session.previewUri, result.evaluations);
			session.slowest = getSlowestIn(transformer, result);
			this.render(session, { kind: 'result', result });
		} catch (error) {
			if (cancellation.token.isCancellationRequested) {
				return;
			}

			const message = error instanceof Error ? error.message : String(error);
			const result: TransformResult = { outcome: 'error', error: { message: `The transformer couldn't be run: ${message}` } };

			this.evaluations.clear(session.previewUri);
			session.slowest = undefined;
			this.render(session, { kind: 'result', result });
		}
	}

	private render(session: PreviewSession, state: PreviewState): void {
		session.state = state;

		const comparison = getComparison(session);
		const expectedUri = session.inputUri && getExpectedUri(session.inputUri);
		const content = renderPreview({
			inputPath: session.inputUri && vscode.workspace.asRelativePath(session.inputUri),
			state,
			lastOutput: session.lastOutput,
			// The lenses are shown exactly when there's an input file (see provideCodeLenses).
			hasLenses: session.inputUri !== undefined,
			expected: comparison && expectedUri && { comparison, path: vscode.workspace.asRelativePath(expectedUri) },
			slowest: state.kind === 'result' ? session.slowest : undefined
		});

		if (content !== session.content) {
			session.content = content;
			this.changed.fire(session.previewUri);
		}

		const lensKey = JSON.stringify(getExpectedLensState(session));

		if (lensKey !== session.expectedLensKey) {
			session.expectedLensKey = lensKey;
			this.lensesChanged.fire();
		}
	}

	/**
	 * Gets the input file that a transformer's preview runs against: the open preview's, or else the one last chosen
	 * for it. Path completion and hover show its values first.
	 */
	async getCurrentInput(transformerUri: vscode.Uri): Promise<vscode.Uri | undefined> {
		return this.sessions.get(getPreviewUri(transformerUri).toString())?.inputUri ?? await this.getChosenInput(transformerUri);
	}

	/**
	 * Finds the open preview of the transformer that a preview, output, or transformer document belongs to, or else
	 * the active one's.
	 */
	private findSession(uri: vscode.Uri | undefined): PreviewSession | undefined {
		const candidate = uri?.scheme === outputScheme ? getTransformerUriOf(uri) : this.getTransformerUri(uri);

		return candidate && this.sessions.get(getPreviewUri(candidate).toString());
	}

	/**
	 * Gets the preview that a command about its expected output applies to, telling the user when it can't be used.
	 */
	private findSessionWithOutput(uri: vscode.Uri | undefined): (PreviewSession & { inputUri: vscode.Uri; lastOutput: string }) | undefined {
		const session = this.findSession(uri);

		if (!session?.inputUri) {
			void vscode.window.showErrorMessage('Open the preview of a Jolt transformer, with an input file, to use its expected output.');
			return undefined;
		}

		if (session.state?.kind !== 'result' || session.state.result.outcome !== 'success' || session.lastOutput === undefined) {
			void vscode.window.showErrorMessage('The preview has no output to compare with the expected one, since the transformer didn\'t run successfully.');
			return undefined;
		}

		return session as PreviewSession & { inputUri: vscode.Uri; lastOutput: string };
	}

	private async saveExpected(uri?: vscode.Uri): Promise<void> {
		const session = this.findSessionWithOutput(uri);

		if (!session) {
			return;
		}

		const expectedUri = getExpectedUri(session.inputUri);
		const open = vscode.workspace.textDocuments.find(x => x.uri.toString() === expectedUri.toString());

		if (open?.isDirty) {
			void vscode.window.showErrorMessage(`${basename(expectedUri)} has unsaved changes. Save or revert them before replacing it with the output.`);
			return;
		}

		const text = session.lastOutput.endsWith('\n') ? session.lastOutput : session.lastOutput + '\n';

		await vscode.workspace.fs.writeFile(expectedUri, new TextEncoder().encode(text));
		// The watcher sees the change too, but the preview shows it straight away.
		session.expectedText = text;

		if (session.state) {
			this.render(session, session.state);
		}
	}

	private async compareWithExpected(uri?: vscode.Uri): Promise<void> {
		const session = this.findSessionWithOutput(uri);

		if (!session) {
			return;
		}

		const expectedUri = getExpectedUri(session.inputUri);

		if (session.expectedText === undefined) {
			void vscode.window.showErrorMessage(`${getInputName(basename(session.inputUri))} has no expected output yet. Use "Save as Expected" to save the current output as the expected one.`);
			return;
		}

		await vscode.commands.executeCommand(
			'vscode.diff',
			expectedUri,
			getOutputUri(session.transformerUri, session.inputUri),
			`${getInputName(basename(session.inputUri))}: Expected ↔ Output`,
			{ preview: true });
	}

	private async openExpected(uri?: vscode.Uri): Promise<void> {
		const session = this.findSession(uri);
		const expectedUri = session?.inputUri && getExpectedUri(session.inputUri);

		if (!expectedUri || !await exists(expectedUri)) {
			void vscode.window.showErrorMessage('The preview\'s input file has no expected output yet. Use "Save as Expected" to save the current output as the expected one.');
			return;
		}

		await vscode.window.showTextDocument(expectedUri, { preview: false });
	}

	/**
	 * Compares the previews again whose input file's expected output has changed (on disk, or in an editor).
	 */
	private expectedChanged(uri: vscode.Uri): void {
		if (!isExpectedFileName(basename(uri))) {
			return;
		}

		for (const session of this.sessions.values()) {
			if (session.inputUri && getExpectedUri(session.inputUri).toString() === uri.toString()) {
				void readExpected(session.inputUri).then(text => {
					// Another input file may have been chosen meanwhile.
					if (session.inputUri && getExpectedUri(session.inputUri).toString() === uri.toString() && session.state) {
						session.expectedText = text;
						this.render(session, session.state);
					}
				});
			}
		}
	}

	private getDocumentId(document: vscode.TextDocument): number {
		let id = this.documentIds.get(document);

		if (id === undefined) {
			id = this.nextDocumentId++;
			this.documentIds.set(document, id);
		}

		return id;
	}

	private inputDeleted(uri: vscode.Uri): void {
		this.sentRevisions.delete(uri.toString());

		for (const session of this.sessions.values()) {
			if (session.inputUri?.toString() === uri.toString()) {
				this.useInput(session, undefined);
			}
		}
	}

	/**
	 * Offers to move the input files of renamed transformers, so that they stay with them.
	 */
	private async moveInputs(files: readonly { oldUri: vscode.Uri; newUri: vscode.Uri }[]): Promise<void> {
		for (const { oldUri, newUri } of files) {
			const oldPrefix = getTransformerPrefix(basename(oldUri));
			const newPrefix = getTransformerPrefix(basename(newUri));

			if (!oldPrefix || !newPrefix) {
				continue;
			}

			const oldFolder = getInputsFolder(oldUri);
			const newFolder = getInputsFolder(newUri);

			if (oldFolder.toString() === newFolder.toString() || !await exists(oldFolder) || await exists(newFolder)) {
				continue;
			}

			const move = 'Move Input Files';
			const answer = await vscode.window.showInformationMessage(
				`Move the preview input files of ${basename(oldUri)} to ${vscode.workspace.asRelativePath(newFolder)} as well, so that they stay with ${basename(newUri)}?`,
				move);

			if (answer !== move) {
				continue;
			}

			await vscode.workspace.fs.createDirectory(vscode.Uri.joinPath(newFolder, '..'));
			await vscode.workspace.fs.rename(oldFolder, newFolder, { overwrite: false });

			const chosen = this.getChosenInputs();
			const oldInput = chosen[oldUri.toString()];

			if (oldInput) {
				delete chosen[oldUri.toString()];
				chosen[newUri.toString()] = vscode.Uri.joinPath(newFolder, basename(vscode.Uri.parse(oldInput))).toString();
				await this.context.workspaceState.update(chosenInputsKey, chosen);
			}
		}
	}

	private getChosenInputs(): Record<string, string> {
		return { ...this.context.workspaceState.get<Record<string, string>>(chosenInputsKey, {}) };
	}

	/**
	 * Gets the input file last chosen for a transformer, as long as it still exists.
	 */
	private async getChosenInput(transformerUri: vscode.Uri): Promise<vscode.Uri | undefined> {
		const chosen = this.getChosenInputs()[transformerUri.toString()];
		const uri = chosen ? vscode.Uri.parse(chosen) : undefined;

		return uri && await exists(uri) ? uri : undefined;
	}

	private rememberInput(session: PreviewSession): void {
		const chosen = this.getChosenInputs();

		if (session.inputUri) {
			chosen[session.transformerUri.toString()] = session.inputUri.toString();
		} else {
			delete chosen[session.transformerUri.toString()];
		}

		void this.context.workspaceState.update(chosenInputsKey, chosen);
	}
}

/**
 * Gets the URI of a transformer's preview document, which has the transformer's URI as its query. The ".jsonc" file
 * name ending shows it as JSON with comments, which are used to describe each run.
 */
export function getPreviewUri(transformerUri: vscode.Uri): vscode.Uri {
	const prefix = getTransformerPrefix(basename(transformerUri)) ?? basename(transformerUri);

	return vscode.Uri.from({
		scheme: previewScheme,
		path: vscode.Uri.joinPath(transformerUri, '..', `${prefix}.preview.jsonc`).path,
		query: transformerUri.toString()
	});
}

/**
 * Gets the URI of the document holding just the output of a transformer's preview, which is compared with the
 * expected output, e.g. multi-item-order.output.json beside the input file, with the transformer's URI as its query.
 */
function getOutputUri(transformerUri: vscode.Uri, inputUri: vscode.Uri): vscode.Uri {
	return vscode.Uri.from({
		scheme: outputScheme,
		path: vscode.Uri.joinPath(inputUri, '..', `${getInputName(basename(inputUri)) ?? basename(inputUri)}.output.json`).path,
		query: transformerUri.toString()
	});
}

/**
 * Gets the file of the output expected from an input file, e.g. .jolt/orders/multi-item-order.expected.json.
 */
export function getExpectedUri(inputUri: vscode.Uri): vscode.Uri {
	return vscode.Uri.joinPath(inputUri, '..', getExpectedFileName(basename(inputUri)) ?? basename(inputUri) + expectedSuffix);
}

/**
 * Reads the output expected from an input file, including any unsaved changes to it, or undefined when it has none.
 */
/** Leaves out the URIs that appeared earlier in the list, keeping the order of the rest. */
function unique(uris: readonly vscode.Uri[]): vscode.Uri[] {
	const seen = new Set<string>();

	return uris.filter(x => !seen.has(x.toString()) && seen.add(x.toString()) !== undefined);
}

/** Reads a transformer, including any changes not yet saved when it's open. */
async function readTransformer(uri: vscode.Uri): Promise<string | undefined> {
	const key = uri.toString();
	const open = vscode.workspace.textDocuments.find(x => x.uri.toString() === key);

	if (open) {
		return open.getText();
	}

	try {
		return new TextDecoder().decode(await vscode.workspace.fs.readFile(uri));
	} catch {
		return undefined;
	}
}

async function readExpected(inputUri: vscode.Uri): Promise<string | undefined> {
	const uri = getExpectedUri(inputUri);

	try {
		const bytes = await vscode.workspace.fs.readFile(uri);
		const open = vscode.workspace.textDocuments.find(x => x.uri.toString() === uri.toString());

		return open ? open.getText() : new TextDecoder().decode(bytes);
	} catch {
		return undefined;
	}
}

/**
 * Compares the output of a preview's latest run with the expected output, if it ran successfully and there is one.
 */
function getComparison(session: PreviewSession): ExpectedComparison | undefined {
	return hasOutput(session) && session.expectedText !== undefined && session.lastOutput !== undefined
		? compareWithExpected(session.expectedText, session.lastOutput)
		: undefined;
}

function getExpectedLensState(session: PreviewSession): ExpectedLensState {
	return { hasOutput: hasOutput(session), hasExpected: session.expectedText !== undefined, comparison: getComparison(session) };
}

/** Whether the latest run of a preview succeeded, so that its output can be compared or saved as the expected one. */
function hasOutput(session: PreviewSession): boolean {
	return session.state?.kind === 'result' && session.state.result.outcome === 'success';
}

function getTransformerUriOf(previewUri: vscode.Uri): vscode.Uri | undefined {
	try {
		return previewUri.query ? vscode.Uri.parse(previewUri.query, true) : undefined;
	} catch {
		return undefined;
	}
}

/**
 * Gets the folder of a transformer's input files, e.g. .jolt/orders/ next to orders.jolt.json.
 */
function getInputsFolder(transformerUri: vscode.Uri): vscode.Uri {
	const prefix = getTransformerPrefix(basename(transformerUri)) ?? basename(transformerUri);

	return vscode.Uri.joinPath(transformerUri, '..', inputsRootFolder, prefix);
}

export async function listInputs(transformerUri: vscode.Uri): Promise<vscode.Uri[]> {
	const folder = getInputsFolder(transformerUri);

	try {
		const entries = await vscode.workspace.fs.readDirectory(folder);

		return entries
			.filter(([name, type]) => type === vscode.FileType.File && getInputName(name))
			.map(([name]) => name)
			.sort((a, b) => a.localeCompare(b))
			.map(x => vscode.Uri.joinPath(folder, x));
	} catch {
		// The transformer has no inputs folder yet.
		return [];
	}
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

function isTestDocument(text: string): boolean {
	const root: unknown = parse(text);

	return typeof root === 'object' && root !== null && !Array.isArray(root) && Array.isArray((root as Record<string, unknown>).testGroups);
}

/**
 * Gets the expressions of the previewed transformer that took the most time of their own in a run, with their text.
 */
function getSlowestIn(transformer: vscode.TextDocument, result: TransformResult): SlowExpression[] {
	const uri = transformer.uri.toString();
	const own = (result.evaluations ?? []).filter(x => vscode.Uri.parse(x.uri).toString() === uri);

	return getSlowest(own).map(x => ({
		text: transformer.getText(new vscode.Range(x.range.start.line, x.range.start.character, x.range.end.line, x.range.end.character)),
		line: x.range.start.line + 1,
		selfMilliseconds: x.selfMilliseconds,
		count: x.count
	}));
}
