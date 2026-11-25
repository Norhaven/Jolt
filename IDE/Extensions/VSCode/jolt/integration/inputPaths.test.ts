// Completion, hover and checking of JSON Paths with the source documents in a transformer's preview input files.
import { strict as assert } from 'node:assert';
import * as vscode from 'vscode';
import { activateExtension, closeAllEditors, cursor, hoverText, labelOf, waitFor, withSetting, workspaceFile } from './helpers';

let transformerCount = 0;

/**
 * Writes a transformer with the given input files and opens it, returning the position marked with ¦.
 */
async function openWithInputs(textWithCursor: string, inputs: Record<string, unknown>): Promise<{ document: vscode.TextDocument; position: vscode.Position }> {
	const prefix = `Paths${++transformerCount}`;
	const uri = workspaceFile(`${prefix}.jolt.json`);

	for (const [name, source] of Object.entries(inputs)) {
		await vscode.workspace.fs.writeFile(
			workspaceFile('.jolt', prefix, `${name}.input.json`),
			new TextEncoder().encode(JSON.stringify({ input: source }, undefined, 4)));
	}

	await vscode.workspace.fs.writeFile(uri, new TextEncoder().encode(textWithCursor.replace(cursor, '')));

	const document = await vscode.workspace.openTextDocument(uri);

	await vscode.window.showTextDocument(document);
	await activateExtension();

	return { document, position: document.positionAt(Math.max(textWithCursor.indexOf(cursor), 0)) };
}

function pathDiagnostics(uri: vscode.Uri): vscode.Diagnostic[] {
	return vscode.languages.getDiagnostics(uri).filter(x => x.source === 'Jolt preview inputs');
}

suite('Input paths', () => {
	teardown(closeAllEditors);

	test('completes the property names of a path from the input files', async () => {
		const { document, position } = await openWithInputs(
			'{ "a": "#valueOf($.order.¦)" }',
			{ first: { order: { country: 'DE', 'first-name': 'Ada' } }, second: { order: { coupon: 'X' } } });

		const list = await vscode.commands.executeCommand<vscode.CompletionList>('vscode.executeCompletionItemProvider', document.uri, position, '.');
		const fields = list.items.filter(x => x.kind === vscode.CompletionItemKind.Field);

		assert.deepEqual(fields.map(labelOf), ['country', 'first-name', 'coupon']);

		// A name that can't follow a dot is written in brackets, replacing the dot.
		const bracketed = fields.find(x => labelOf(x) === 'first-name')!;

		assert.equal(bracketed.insertText, '[\'first-name\']');
		assert.equal((bracketed.range as vscode.Range).start.character, position.character - 1);
	});

	test('shows the value at a path in each input file on hover', async () => {
		const { document } = await openWithInputs(
			'{ "a": "#valueOf($.order.country)" }',
			{ first: { order: { country: 'DE' } }, second: { order: {} } });

		const text = document.getText();
		const hovers = await vscode.commands.executeCommand<vscode.Hover[]>('vscode.executeHoverProvider', document.uri, document.positionAt(text.indexOf('country') + 2));
		const shown = hoverText(hovers);

		assert.match(shown, /\*\*first\*\*: string/);
		assert.match(shown, /"DE"/);
		assert.match(shown, /\*\*second\*\*: \*no value\*/);
	});

	test('points out a path that no input file has a value at, and updates when an input changes', async () => {
		const { document } = await openWithInputs(
			'{ "a": "#valueOf($.order.nickname)", "b": "$.order.country", "c": "#valueOf($.order.missing) ?? 1" }',
			{ first: { order: { country: 'DE' } } });

		const [diagnostic] = await waitFor(() => pathDiagnostics(document.uri).length > 0 && pathDiagnostics(document.uri), 'the missing path to be pointed out');

		assert.equal(pathDiagnostics(document.uri).length, 1);
		assert.equal(diagnostic.severity, vscode.DiagnosticSeverity.Information);
		assert.match(diagnostic.message, /"first" has no value at \$\.order\.nickname/);
		assert.equal(document.getText(diagnostic.range), 'nickname');

		await vscode.workspace.fs.writeFile(
			vscode.Uri.joinPath(document.uri, '..', '.jolt', document.uri.path.split('/').pop()!.replace('.jolt.json', ''), 'first.input.json'),
			new TextEncoder().encode(JSON.stringify({ input: { order: { country: 'DE', nickname: 'Al' } } })));

		await waitFor(() => pathDiagnostics(document.uri).length === 0, 'the path to be found once an input has it');

		await withSetting('jolt.preview.reportMissingPaths', false, async () => {
			const { document: other } = await openWithInputs('{ "a": "$.nope" }', { first: {} });

			// Gives the check time to run, as there's nothing to wait for when it doesn't.
			await new Promise(resolve => setTimeout(resolve, 1000));
			assert.deepEqual(pathDiagnostics(other.uri), []);
		});
	});
});
