// Getting started: the New Transformer command and the walkthrough.
import { strict as assert } from 'node:assert';
import * as vscode from 'vscode';
import { activateExtension, closeAllEditors, extensionId, waitFor, withSetting, workspaceFile } from './helpers';

interface WalkthroughStep {
	id: string;
	description: string;
	media: { markdown?: string };
}

suite('Getting started', () => {
	teardown(closeAllEditors);

	test('New Transformer creates a transformer and an input file, and previews it', async () => {
		await activateExtension();

		const folder = workspaceFile('Onboarding');

		await vscode.workspace.fs.createDirectory(folder);

		const created = await vscode.commands.executeCommand<vscode.Uri>('jolt.newTransformer', folder, 'orders.jolt.json');
		const transformerUri = vscode.Uri.joinPath(folder, 'orders.jolt.json');

		assert.equal(created?.toString(), transformerUri.toString());
		await vscode.workspace.fs.stat(vscode.Uri.joinPath(folder, '.jolt', 'orders', 'example.input.json'));

		// The sample runs as it is, without problems.
		const preview = await waitFor(() => {
			const text = vscode.workspace.textDocuments.find(x => x.uri.scheme === 'jolt-preview' && x.uri.query === transformerUri.toString())?.getText();

			return text?.includes('Ran in') && text;
		}, 'the preview of the new transformer');
		const output = JSON.parse(preview.split(/\r?\n/).filter(x => !x.startsWith('//')).join('\n'));

		assert.deepEqual(output, {
			customer: 'ADA LOVELACE',
			itemCount: 2,
			lines: [{ sku: 'A-100', total: 25 }, { sku: 'B-200', total: 4 }]
		});

		await waitFor(() => vscode.languages.getDiagnostics(transformerUri).length === 0 || undefined, 'no problems in the new transformer', 5000);

		// A transformer of the same name isn't overwritten.
		const again = await vscode.commands.executeCommand<vscode.Uri | undefined>('jolt.newTransformer', folder, 'orders');

		assert.equal(again, undefined);
	});

	test('New Transformer creates JSONC files when the setting asks for them', async () => {
		await activateExtension();

		const folder = workspaceFile('OnboardingJsonc');

		await vscode.workspace.fs.createDirectory(folder);

		const created = await withSetting('jolt.files.createAsJsonc', true, () =>
			Promise.resolve(vscode.commands.executeCommand<vscode.Uri>('jolt.newTransformer', folder, 'orders')));
		const transformerUri = vscode.Uri.joinPath(folder, 'orders.jolt.jsonc');

		assert.equal(created?.toString(), transformerUri.toString());
		await vscode.workspace.fs.stat(vscode.Uri.joinPath(folder, '.jolt', 'orders', 'example.input.jsonc'));

		// The preview finds the JSONC input file and runs the sample with it.
		await waitFor(() => vscode.workspace.textDocuments
			.find(x => x.uri.scheme === 'jolt-preview' && x.uri.query === transformerUri.toString())?.getText().includes('Ran in'),
			'the preview of the new JSONC transformer');
	});

	test('Create Methods File lists the methods that transformers use, and adds those missing from an existing one', async () => {
		await activateExtension();

		const folder = workspaceFile('MethodsFile');
		const transformerUri = vscode.Uri.joinPath(folder, 'nested', 'shipping.jolt.json');
		const write = (uri: vscode.Uri, text: string) => vscode.workspace.fs.writeFile(uri, new TextEncoder().encode(text));

		// #greet is listed by the workspace's methods file already, so it's left out.
		await write(transformerUri, JSON.stringify({ a: '#shipTo($.a, @x: @x.id)', b: '#greet($.b)', c: '#transformWith($.c, \'part\')' }));

		const methodsUri = await vscode.commands.executeCommand<vscode.Uri>('jolt.createMethodsFile', folder);

		assert.equal(methodsUri?.toString(), vscode.Uri.joinPath(folder, '.jolt', 'methods.json').toString());

		const created = JSON.parse(new TextDecoder().decode(await vscode.workspace.fs.readFile(methodsUri)));

		assert.deepEqual(created, {
			transformers: ['part'],
			methods: [{ name: 'shipTo', description: '', parameters: [{ name: 'arg1', kind: 'value' }, { name: 'arg2', kind: 'lambda', lambdaVariables: ['x'] }] }]
		});
		assert.equal(vscode.window.activeTextEditor?.document.uri.toString(), methodsUri.toString());

		// A newly used method is added to it, and those that it has already aren't added again.
		await write(transformerUri, JSON.stringify({ a: '#shipTo($.a, @x: @x.id)', d: '#weigh($.d)' }));
		await vscode.commands.executeCommand('jolt.createMethodsFile', folder);

		const document = await vscode.workspace.openTextDocument(methodsUri);

		assert.deepEqual(JSON.parse(document.getText()).methods.map((x: { name: string }) => x.name), ['shipTo', 'weigh']);
		await document.save();
	});

	test('the walkthrough\'s steps have their pages, and use commands that exist', async () => {
		await activateExtension();

		const extension = vscode.extensions.getExtension(extensionId)!;
		const steps: WalkthroughStep[] = extension.packageJSON.contributes.walkthroughs[0].steps;
		const commands = new Set(await vscode.commands.getCommands());

		assert.ok(steps.length >= 4);

		for (const step of steps) {
			await vscode.workspace.fs.stat(vscode.Uri.joinPath(extension.extensionUri, step.media.markdown!));

			for (const [, command, args] of step.description.matchAll(/\(command:([\w.]+)(?:\?([^)]*))?\)/g)) {
				assert.ok(commands.has(command), `${step.id} uses ${command}`);

				// Each step links to its own page.
				if (command === 'jolt.showWalkthroughPage') {
					assert.deepEqual(JSON.parse(decodeURIComponent(args)), [step.media.markdown!.replace(/^walkthrough\/|\.md$/g, '')]);
				}
			}

			assert.match(step.description, /\[Learn more\]\(command:jolt\.showWalkthroughPage\?/, `${step.id} links to its page`);
		}
	});
});
