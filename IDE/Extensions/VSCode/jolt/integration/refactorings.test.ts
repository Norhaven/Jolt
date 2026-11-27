// Refactorings, as code actions in the editor. Expressions are read by the language server, so none are offered until
// it's running.
import { strict as assert } from 'node:assert';
import * as vscode from 'vscode';
import { closeAllEditors, openTransformer, waitFor, withSetting } from './helpers';

async function getRefactorings(document: vscode.TextDocument, range: vscode.Range): Promise<vscode.CodeAction[]> {
	return vscode.commands.executeCommand<vscode.CodeAction[]>('vscode.executeCodeActionProvider', document.uri, range, vscode.CodeActionKind.Refactor.value);
}

/** Waits until the refactorings include one with the given title, which they do once the language server is running. */
async function waitForRefactoring(document: vscode.TextDocument, range: vscode.Range, title: string): Promise<vscode.CodeAction> {
	return waitFor(async () => (await getRefactorings(document, range)).find(x => x.title === title), `'${title}' to be offered`);
}

async function applyRefactoring(document: vscode.TextDocument, range: vscode.Range, title: string): Promise<string> {
	const action = await waitForRefactoring(document, range, title);

	assert.ok(action.edit);
	assert.ok(await vscode.workspace.applyEdit(action.edit));

	return document.getText();
}

const toPipe = 'Convert to pipe into \'#toUpperCase\'';

suite('Refactorings', () => {
	teardown(closeAllEditors);

	test('converts between nested calls and pipes', async () => {
		const { document, position } = await openTransformer('{ "a": "#¦toUpperCase(#trim($.name))" }');
		const at = new vscode.Range(position, position);

		assert.equal(await applyRefactoring(document, at, toPipe), '{ "a": "#trim($.name)->#toUpperCase()" }');

		const pipeTarget = document.positionAt(document.getText().indexOf('toUpperCase'));

		assert.equal(await applyRefactoring(document, new vscode.Range(pipeTarget, pipeTarget), 'Convert to nested call of \'#toUpperCase\''), '{ "a": "#toUpperCase(#trim($.name))" }');
	});

	test('extracts an expression to a variable, and inlines it again', async () => {
		const { document } = await openTransformer('{\n    "a": "#trim($.order.country)"\n}');
		const start = document.positionAt(document.getText().indexOf('$.order'));
		const selection = new vscode.Range(start, start.translate(0, '$.order.country'.length));

		assert.equal(
			await applyRefactoring(document, selection, 'Extract to variable'),
			'{\n    "@country": "#valueOf($.order.country)",\n    "a": "#trim(@country)"\n}');

		const variable = document.positionAt(document.getText().indexOf('@country)') + 1);

		assert.equal(await applyRefactoring(document, new vscode.Range(variable, variable), 'Inline \'@country\''), '{\n    "a": "#trim(#valueOf($.order.country))"\n}');
	});

	test('a refactoring that would change the transformer isn\'t applied', async () => {
		// The Refactor menu shows why, but disabled actions aren't returned by executeCodeActionProvider.
		const { document, position } = await openTransformer('{ "a": "@x?->#¦trim()" }');
		const variable = document.positionAt(document.getText().indexOf('@x'));

		// Once the server reads the expression, the variable can be extracted, but the pipe isn't converted.
		await waitForRefactoring(document, new vscode.Range(variable, variable.translate(0, 2)), 'Extract to variable');

		const refactorings = await getRefactorings(document, new vscode.Range(position, position));

		assert.deepEqual(refactorings.filter(x => x.title.startsWith('Convert')).map(x => x.title), []);
	});
});

suite('Try Refactorings', () => {
	teardown(async () => {
		await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');
		await closeAllEditors();
	});

	test('opens a sample transformer with a place to try each refactoring', async () => {
		// The language server has to be running, which the earlier tests waited for.
		await vscode.commands.executeCommand('jolt.tryRefactorings');

		const editor = vscode.window.activeTextEditor!;
		const document = editor.document;
		const text = document.getText();
		const at = (offset: number) => new vscode.Range(document.positionAt(offset), document.positionAt(offset));
		const titles = async (range: vscode.Range) => (await getRefactorings(document, range)).map(x => x.title);

		assert.equal(document.languageId, 'jolt');
		assert.equal(document.isUntitled, true);
		await waitForRefactoring(document, editor.selection, toPipe);
		assert.deepEqual(await titles(editor.selection), [toPipe]);
		assert.ok((await titles(at(text.indexOf('@items)') + 1))).includes('Inline \'@items\''));

		const length = text.indexOf('#length(@items)');
		const selection = new vscode.Range(document.positionAt(length), document.positionAt(length + '#length(@items)'.length));

		assert.ok((await titles(selection)).includes('Extract to variable'));
	});
});

suite('Refactorings without the language server', () => {
	teardown(closeAllEditors);

	test('none are offered while validation is turned off, since the language server reads the expressions', async () => {
		const { document, position } = await openTransformer('{ "a": "#¦toUpperCase(#trim($.name))" }');
		const at = new vscode.Range(position, position);

		await waitForRefactoring(document, at, toPipe);

		await withSetting('jolt.validation.enabled', false, async () => {
			await waitFor(async () => (await getRefactorings(document, at)).length === 0 || undefined, 'the refactorings to stop being offered');
		});

		// They're offered again once it's running.
		await waitForRefactoring(document, at, toPipe);
	});
});
