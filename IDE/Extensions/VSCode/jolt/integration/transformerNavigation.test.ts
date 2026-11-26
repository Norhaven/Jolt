// Going to the transformers that #transformWith calls name.
import { strict as assert } from 'node:assert';
import * as vscode from 'vscode';
import { activateExtension, closeAllEditors, hoverText, workspaceFile } from './helpers';

async function write(uri: vscode.Uri, text: string): Promise<void> {
	await vscode.workspace.fs.writeFile(uri, new TextEncoder().encode(text));
}

function targetOf(result: (vscode.Location | vscode.LocationLink)[]): vscode.Uri[] {
	return result.map(x => 'targetUri' in x ? x.targetUri : x.uri);
}

suite('Transformer navigation', () => {
	teardown(closeAllEditors);

	test('goes to the transformer that #transformWith names, by its file name or its path in the methods file', async () => {
		const folder = workspaceFile('Navigation');
		const named = vscode.Uri.joinPath(folder, 'parts', 'address.jolt.json');
		const mapped = vscode.Uri.joinPath(folder, 'elsewhere', 'mapped-file.jolt.json');
		const methodsFile = vscode.Uri.joinPath(folder, '.jolt', 'methods.json');
		const caller = vscode.Uri.joinPath(folder, 'Caller.jolt.json');
		const text = '{\n  "a": "#transformWith($.a, \'address\')",\n  "b": "$.b->#transformWith(\'mapped\')",\n  "c": "#transformWith($.c, \'listedOnly\')"\n}';

		await write(named, '{}');
		await write(mapped, '{}');
		await write(methodsFile, JSON.stringify({ transformers: [{ name: 'mapped', path: 'elsewhere/mapped-file.jolt.json' }, 'listedOnly', 'address'] }, undefined, 2));
		await write(caller, text);

		const document = await vscode.workspace.openTextDocument(caller);

		await vscode.window.showTextDocument(document);
		await activateExtension();

		const definitionAt = (name: string) => vscode.commands.executeCommand<(vscode.Location | vscode.LocationLink)[]>(
			'vscode.executeDefinitionProvider', caller, document.positionAt(text.indexOf(`'${name}'`) + 2));

		assert.deepEqual(targetOf(await definitionAt('address')).map(x => x.toString()), [named.toString()]);
		assert.deepEqual(targetOf(await definitionAt('mapped')).map(x => x.toString()), [mapped.toString()]);

		// Without a file, it goes to where the methods file lists the name.
		const listed = await definitionAt('listedOnly');

		assert.deepEqual(targetOf(listed).map(x => x.toString()), [methodsFile.toString()]);

		// The names with a file are links to it.
		const links = await vscode.commands.executeCommand<vscode.DocumentLink[]>('vscode.executeLinkProvider', caller);

		assert.deepEqual(links.map(x => [document.getText(x.range), x.target?.toString()]), [['address', named.toString()], ['mapped', mapped.toString()]]);

		const hovers = await vscode.commands.executeCommand<vscode.Hover[]>('vscode.executeHoverProvider', caller, document.positionAt(text.indexOf('\'mapped\'') + 2));

		assert.match(hoverText(hovers), /mapped-file\.jolt\.json/);
	});
});
