// Validation of the transformers in the workspace that aren't open.
import { strict as assert } from 'node:assert';
import * as vscode from 'vscode';
import { activateExtension, closeAllEditors, codeOf, joltDiagnostics, waitFor, waitForDiagnostic, workspaceFile } from './helpers';

const undeclaredVariable = 'JLT562';

async function writeFile(uri: vscode.Uri, text: string): Promise<void> {
	await vscode.workspace.fs.writeFile(uri, new TextEncoder().encode(text));
}

suite('Workspace validation', () => {
	teardown(closeAllEditors);

	test('reports problems in transformers that aren\'t open, and keeps them up to date', async () => {
		const uri = workspaceFile('Closed.jolt.json');

		await writeFile(uri, '{ "a": "@missing" }');
		await activateExtension();
		await vscode.commands.executeCommand('jolt.validateWorkspace');

		assert.ok(!vscode.workspace.textDocuments.some(x => x.uri.toString() === uri.toString()), 'the transformer should not have been opened');
		await waitForDiagnostic(uri, undeclaredVariable);

		// Changes on disk are validated again.
		await writeFile(uri, '{ "a": "@missing", "b": "@alsoMissing" }');
		await waitFor(() => joltDiagnostics(uri).length === 2, 'both undeclared variables to be reported after the change');

		await writeFile(uri, '{ "a": 1 }');
		await waitFor(() => joltDiagnostics(uri).length === 0, 'the problems to be cleared after fixing them');

		// A new transformer is validated once the workspace has been.
		const created = workspaceFile('Created.jolt.json');

		await writeFile(created, '{ "a": "@missing" }');
		await waitForDiagnostic(created, undeclaredVariable);

		await vscode.workspace.fs.delete(created);
		await waitFor(() => joltDiagnostics(created).length === 0, 'the problems of a deleted transformer to be cleared');
	});

	test('an open transformer\'s problems are reported once, by the language server', async () => {
		const uri = workspaceFile('OpenedLater.jolt.json');

		await writeFile(uri, '{ "a": "@missing" }');
		await activateExtension();
		await vscode.commands.executeCommand('jolt.validateWorkspace');
		await waitForDiagnostic(uri, undeclaredVariable);

		const document = await vscode.workspace.openTextDocument(uri);

		await vscode.window.showTextDocument(document);

		// Edits that aren't saved are what the language server validates, so the problem goes away with them.
		const edit = new vscode.WorkspaceEdit();

		edit.replace(uri, new vscode.Range(document.positionAt(0), document.positionAt(document.getText().length)), '{ "a": 1 }');
		assert.ok(await vscode.workspace.applyEdit(edit));

		await waitFor(
			() => joltDiagnostics(uri).filter(x => codeOf(x) === undeclaredVariable).length === 0,
			'the problem to be cleared by the unsaved edit, with no copy left from validating the file');
	});
});
