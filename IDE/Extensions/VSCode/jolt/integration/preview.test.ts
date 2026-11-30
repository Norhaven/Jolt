// The preview, which runs a transformer against an input file with the language server and shows its output.
import { strict as assert } from 'node:assert';
import * as vscode from 'vscode';
import { activateExtension, closeAllEditors, hoverText, waitFor, withSetting, workspaceFile } from './helpers';

let transformerCount = 0;

/**
 * Writes a transformer with a single input file (so that the preview uses it) and opens it.
 */
async function openWithInput(transformer: string, inputFile: unknown): Promise<{ transformer: vscode.TextDocument; inputUri: vscode.Uri }> {
	const prefix = `Preview${++transformerCount}`;
	const transformerUri = workspaceFile(`${prefix}.jolt.json`);
	const inputUri = workspaceFile('.jolt', prefix, 'example.input.json');

	await vscode.workspace.fs.writeFile(transformerUri, new TextEncoder().encode(transformer));
	await vscode.workspace.fs.writeFile(inputUri, new TextEncoder().encode(JSON.stringify(inputFile, null, 4)));

	const document = await vscode.workspace.openTextDocument(transformerUri);

	await vscode.window.showTextDocument(document);
	await activateExtension();

	return { transformer: document, inputUri };
}

function findPreview(transformer: vscode.TextDocument): vscode.TextDocument | undefined {
	return vscode.workspace.textDocuments.find(x => x.uri.scheme === 'jolt-preview' && x.uri.query === transformer.uri.toString());
}

/** Waits for the preview's output (the text after its comments) to satisfy the check. */
async function waitForPreview(transformer: vscode.TextDocument, check: (text: string) => boolean, message: string): Promise<string> {
	return waitFor(() => {
		const text = findPreview(transformer)?.getText();

		return text !== undefined && check(text) && text;
	}, message);
}

function outputOf(previewText: string): unknown {
	return JSON.parse(previewText.split(/\r?\n/).filter(x => !x.startsWith('//')).join('\n'));
}

async function replaceAll(document: vscode.TextDocument, text: string): Promise<void> {
	const edit = new vscode.WorkspaceEdit();

	edit.replace(document.uri, new vscode.Range(document.positionAt(0), document.positionAt(document.getText().length)), text);
	assert.ok(await vscode.workspace.applyEdit(edit));
}

suite('Preview', () => {
	teardown(closeAllEditors);

	test('shows the output, and runs again when the transformer or the unsaved input file changes', async () => {
		const { transformer, inputUri } = await openWithInput('{ "name": "#valueOf($.customer.name)" }', { input: { customer: { name: 'Ada' } } });

		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);

		const first = await waitForPreview(transformer, x => x.includes('Ran in'), 'the first run');

		assert.match(first, /^\r?\n\/\/ Input: .*example\.input\.json/);
		assert.deepEqual(outputOf(first), { name: 'Ada' });

		await replaceAll(transformer, '{ "customer": "#valueOf($.customer.name)" }');
		await waitForPreview(transformer, x => x.includes('"customer"'), 'the output of the changed transformer');

		const input = await vscode.workspace.openTextDocument(inputUri);

		await replaceAll(input, JSON.stringify({ input: { customer: { name: 'Grace' } } }));

		const changed = await waitForPreview(transformer, x => x.includes('Grace'), 'the output with the unsaved input file');

		assert.deepEqual(outputOf(changed), { customer: 'Grace' });
	});

	test('custom methods return their mocks, and calling one without a mock is reported', async () => {
		const { transformer, inputUri } = await openWithInput(
			'{ "greeting": "#greet($.name)" }',
			{ input: { name: 'Ada' }, mocks: { greet: { returns: 'Hello, Ada' } } });

		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);

		const mocked = await waitForPreview(transformer, x => x.includes('Ran in'), 'the run with the mock');

		assert.deepEqual(outputOf(mocked), { greeting: 'Hello, Ada' });

		// The methods file lists #greet, so without a mock the preview can't call it.
		const input = await vscode.workspace.openTextDocument(inputUri);

		await replaceAll(input, JSON.stringify({ input: { name: 'Ada' } }));

		const missing = await waitForPreview(transformer, x => x.includes('has no mock'), 'the missing mock to be reported');

		assert.match(missing, /Showing the output from the last successful run/);
	});

	test('a transformer with errors is not run', async () => {
		const { transformer } = await openWithInput('{ "a": "@missing" }', { input: {} });

		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);

		await waitForPreview(transformer, x => x.includes('Not run, since the transformer has 1 error'), 'the run to be skipped');
	});

	test('lenses open the only input file or switch between several, and offer to create a new one', async () => {
		const { transformer, inputUri } = await openWithInput('{ "a": "#valueOf($.a)" }', { input: { a: 1 } });

		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);
		await waitForPreview(transformer, x => x.includes('Ran in'), 'the first run');

		const codeLenses = () => vscode.commands.executeCommand<vscode.CodeLens[]>('vscode.executeCodeLensProvider', findPreview(transformer)!.uri);
		const lensesOf = async () => (await codeLenses()).map(x => ({ title: x.command?.title, command: x.command?.command }));

		// The lenses go above a blank first line, so that they have space below them.
		assert.deepEqual((await codeLenses()).map(x => x.range.start.line), [0, 0, 0]);
		assert.deepEqual(await lensesOf(), [
			{ title: '$(go-to-file) Input: example', command: 'jolt.openPreviewInput' },
			{ title: '$(add) New Input File', command: 'jolt.newPreviewInput' },
			{ title: '$(save) Save as Expected', command: 'jolt.saveExpectedOutput' }
		]);

		await vscode.workspace.fs.writeFile(vscode.Uri.joinPath(inputUri, '..', 'another.input.json'), new TextEncoder().encode('{ "input": {} }'));

		await waitFor(async () => (await lensesOf())[0]?.command === 'jolt.choosePreviewInput', 'the lens to switch between the input files');

		assert.deepEqual((await lensesOf())[0], { title: '$(list-selection) Input: example $(chevron-down)', command: 'jolt.choosePreviewInput' });
	});

	test('the output can be saved as the expected one, and is compared with it as it changes', async () => {
		const { transformer, inputUri } = await openWithInput('{ "total": "#valueOf($.a)" }', { input: { a: 1 } });
		const expectedUri = vscode.Uri.joinPath(inputUri, '..', 'example.expected.json');

		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);
		await waitForPreview(transformer, x => x.includes('Ran in'), 'the first run');

		const lensTitles = async () => (await vscode.commands.executeCommand<vscode.CodeLens[]>('vscode.executeCodeLensProvider', findPreview(transformer)!.uri))
			.map(x => x.command?.title);

		await vscode.commands.executeCommand('jolt.saveExpectedOutput', findPreview(transformer)!.uri);

		assert.deepEqual(JSON.parse(new TextDecoder().decode(await vscode.workspace.fs.readFile(expectedUri))), { total: 1 });
		await waitForPreview(transformer, x => x.includes('// Matches the expected output in'), 'the output to match the expected one');
		await waitFor(async () => (await lensTitles()).includes('$(pass) Matches Expected'), 'the lens to show that it matches');

		// A change to the input changes the output, which then differs from the expected one.
		const input = await vscode.workspace.openTextDocument(inputUri);

		await replaceAll(input, JSON.stringify({ input: { a: 2 } }));
		await waitForPreview(transformer, x => x.includes('// Differs from the expected output in'), 'the output to differ from the expected one');
		await waitFor(async () => (await lensTitles()).includes('$(diff) Differs from Expected'), 'the lens to compare them');

		await vscode.commands.executeCommand('jolt.compareWithExpectedOutput', findPreview(transformer)!.uri);

		const diff = await waitFor(
			() => vscode.window.tabGroups.all.flatMap(x => x.tabs).find(x => x.input instanceof vscode.TabInputTextDiff),
			'the comparison to be opened');
		const diffInput = diff.input as vscode.TabInputTextDiff;

		assert.equal(diffInput.original.toString(), expectedUri.toString());
		assert.deepEqual(JSON.parse((await vscode.workspace.openTextDocument(diffInput.modified)).getText()), { total: 2 });

		// Changing the expected output (in any formatting) is compared again.
		await vscode.workspace.fs.writeFile(expectedUri, new TextEncoder().encode('{"total":2.0}'));
		await waitForPreview(transformer, x => x.includes('// Matches the expected output in'), 'the output to match the changed expected one');
	});
	test('runs the transformers that #transformWith calls, with the input file mocks, and again as they change', async () => {
		const folder = workspaceFile('PreviewCalls');
		const write = (uri: vscode.Uri, value: unknown) => vscode.workspace.fs.writeFile(uri, new TextEncoder().encode(typeof value === 'string' ? value : JSON.stringify(value, null, 4)));
		const called = vscode.Uri.joinPath(folder, 'parts', 'ship-to.jolt.json');
		const callerUri = vscode.Uri.joinPath(folder, 'Order.jolt.json');

		// The methods file gives the file of 'shipping', and the custom method that only it calls.
		await write(vscode.Uri.joinPath(folder, '.jolt', 'methods.json'), {
			transformers: [{ name: 'shipping', path: 'parts/ship-to.jolt.json' }, 'nowhere'],
			methods: [{ name: 'lookupRegion' }]
		});
		await write(called, { city: '#valueOf($.city)', region: '#lookupRegion($.country)' });
		await write(callerUri, { shipTo: "#transformWith($.address, 'shipping')", other: '#valueOf($.id)' });
		await write(vscode.Uri.joinPath(folder, '.jolt', 'Order', 'example.input.json'), {
			input: { id: 7, address: { city: 'Berlin', country: 'DE' } },
			mocks: { lookupRegion: { cases: [{ args: ['DE'], returns: 'EMEA' }] } }
		});

		const transformer = await vscode.workspace.openTextDocument(callerUri);

		await vscode.window.showTextDocument(transformer);
		await activateExtension();
		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);

		const first = await waitForPreview(transformer, x => x.includes('Ran in'), 'the run with the called transformer');

		assert.deepEqual(outputOf(first), { shipTo: { city: 'Berlin', region: 'EMEA' }, other: 7 });

		// Unsaved changes to the called transformer are run too.
		const calledDocument = await vscode.workspace.openTextDocument(called);

		await replaceAll(calledDocument, JSON.stringify({ town: '#valueOf($.city)' }));

		const changed = await waitForPreview(transformer, x => x.includes('"town"'), 'the output of the changed called transformer');

		assert.deepEqual(outputOf(changed), { shipTo: { town: 'Berlin' }, other: 7 });

		// A name without a file is pointed out once it's called.
		await replaceAll(transformer, JSON.stringify({ a: "#transformWith($.address, 'nowhere')" }));
		await waitForPreview(transformer, x => x.includes("No file was found for the transformer 'nowhere'"), 'the name without a file to be pointed out');
	});

	test('without a transformer in the current editor, previews the one shown in another editor', async () => {
		const { transformer } = await openWithInput('{ "shown": "#valueOf($.a)" }', { input: { a: 'beside' } });

		// Another file is in the current editor, as the Welcome page is when the walkthrough's button is clicked.
		await vscode.window.showTextDocument(await vscode.workspace.openTextDocument({ content: 'notes', language: 'plaintext' }), vscode.ViewColumn.Beside);
		await vscode.commands.executeCommand('jolt.openPreview');

		const text = await waitForPreview(transformer, x => x.includes('Ran in'), 'the preview of the transformer shown beside');

		assert.deepEqual(outputOf(text), { shown: 'beside' });
	});

	test('shows each expression\'s intermediate values and time in the transformer, until it changes', async () => {
		const { transformer } = await openWithInput(
			'{\n    "#foreach(@i in $.items) into \'doubled\'": [ "@i * 2" ],\n    "total": "#sum($.items)"\n}',
			{ input: { items: [1, 2, 3] } });
		const wholeRange = new vscode.Range(0, 0, transformer.lineCount, 0);
		const hintLabels = async () => (await vscode.commands.executeCommand<vscode.InlayHint[]>('vscode.executeInlayHintProvider', transformer.uri, wholeRange))
			.map(x => typeof x.label === 'string' ? x.label : x.label.map(part => part.value).join(''));

		await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);

		const preview = await waitForPreview(transformer, x => x.includes('Ran in'), 'the first run');

		assert.match(preview, /\/\/ Slowest expressions \(their own time, approximate\):/);

		// The loop's template is evaluated once for each item, and the sum once.
		const labels = await waitFor(async () => {
			const found = await hintLabels();

			return found.some(x => x.startsWith('= 6 ')) && found;
		}, 'the hints of the run');

		assert.ok(labels.some(x => /^×3 = 2, … · /.test(x)), `a hint for the loop's template, in ${JSON.stringify(labels)}`);
		assert.ok(labels.some(x => /^= 6 · .* ms$/.test(x)), `a hint for the sum, in ${JSON.stringify(labels)}`);

		// Hovering over the path within the sum shows its value, then the whole expression's.
		const sum = transformer.getText().lastIndexOf('$.items)');
		const hover = hoverText(await vscode.commands.executeCommand<vscode.Hover[]>('vscode.executeHoverProvider', transformer.uri, transformer.positionAt(sum + 2)));

		assert.match(hover, /\*\*JSON Path\*\* `\$\.items`/);
		assert.match(hover, /```json\n\[1,2,3\]\n```/);
		assert.match(hover, /\*\*Expression\*\* `#sum\(\$\.items\)`/);
		assert.match(hover, /Time: .* ms in all/);

		// The hints are for the text that ran, so they go as soon as it changes, and come back with the next run.
		await replaceAll(transformer, '{\n    "total": "#sum($.items) + 1"\n}');

		assert.deepEqual(await hintLabels(), []);

		await waitFor(async () => (await hintLabels()).some(x => x.startsWith('= 7 ')), 'the hints of the run after the change');
	});

	test('shows no intermediate values when they are turned off', async () => {
		const { transformer } = await openWithInput('{ "total": "#sum($.items)" }', { input: { items: [1, 2] } });

		await withSetting('jolt.preview.intermediateValues', 'off', async () => {
			await vscode.commands.executeCommand('jolt.openPreview', transformer.uri);

			const preview = await waitForPreview(transformer, x => x.includes('Ran in'), 'the run');
			const hints = await vscode.commands.executeCommand<vscode.InlayHint[]>('vscode.executeInlayHintProvider', transformer.uri, new vscode.Range(0, 0, 1, 0));

			assert.deepEqual(hints, []);
			assert.doesNotMatch(preview, /Slowest expressions/);
		});
	});
});
