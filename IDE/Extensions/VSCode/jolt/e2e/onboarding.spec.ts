// Getting started, and refactorings, as they appear in VS Code.
import * as fs from 'node:fs';
import * as path from 'node:path';
import { expect, test } from './vscode';

test.describe('Getting started', () => {
	test('New Transformer asks for a name, and opens the new transformer with its preview', async ({ vscode }) => {
		const transformer = path.join(vscode.workspace, 'e2e-orders.jolt.json');

		try {
			await vscode.closeAllEditors();
			await vscode.runCommand('Jolt: New Transformer...');

			// The name is typed once its box has replaced the Command Palette's.
			await vscode.page.locator('.quick-input-widget .quick-input-box input[placeholder="e.g. orders"]').fill('e2e-orders');
			await vscode.page.keyboard.press('Enter');

			await expect(vscode.page.locator('.tab', { hasText: 'e2e-orders.jolt.json' }).first()).toBeVisible();
			// The preview is found by the input file named in its header, since the transformer's editor also shows its
			// output values as inlay hints once the preview has run.
			const preview = vscode.page.locator('.editor-instance .view-lines', { hasText: 'example.input.json' });

			await expect(preview).toContainText('ADA LOVELACE', { timeout: 30000 });
		} finally {
			await vscode.closeAllEditors();
			fs.rmSync(transformer, { force: true });
			fs.rmSync(path.join(vscode.workspace, '.jolt', 'e2e-orders'), { recursive: true, force: true });
		}
	});

	test('Get Started opens the walkthrough', async ({ vscode }) => {
		await vscode.runCommand('Jolt: Get Started with Jolt');

		const walkthrough = vscode.page.locator('.gettingStartedContainer');

		await expect(walkthrough).toContainText('Get Started with Jolt');
		await expect(walkthrough).toContainText('Create a transformer');
		await expect(walkthrough).toContainText('See what it produces');
		await expect(walkthrough).toContainText('Describe your application\'s methods');
		await expect(walkthrough).toContainText('Check every transformer');

		// The Command Palette doesn't open from within the walkthrough, so its tab is closed instead.
		const tab = vscode.page.locator('.tab.active');

		await tab.hover();
		await tab.locator('.tab-actions .action-label').click();
		await expect(walkthrough).toBeHidden();
	});
});

test('the walkthrough\'s Open Preview button asks for the transformer to preview', async ({ vscode }) => {
	// An input file for the transformer, so that its preview runs without asking for one.
	const inputs = path.join(vscode.workspace, '.jolt', 'Transformer');

	fs.mkdirSync(inputs, { recursive: true });
	fs.writeFileSync(path.join(inputs, 'walkthrough.input.json'), JSON.stringify({ input: { from: 'walkthrough' } }));

	try {
		await vscode.closeAllEditors();
		await vscode.runCommand('Jolt: Get Started with Jolt');

		const walkthrough = vscode.page.locator('.gettingStartedContainer');

		await walkthrough.getByText('See what it produces', { exact: true }).first().click();
		await walkthrough.getByRole('button', { name: 'Open Preview' }).click();

		const picker = vscode.page.locator('.quick-input-widget .quick-input-box input[placeholder="Choose the transformer to preview"]');

		await picker.fill('Transformer.jolt.json');
		// The list is filtered as it's typed, so it's only accepted once the transformer is the one chosen.
		// The step's page may still be loading beside it, and take the focus when it's done, so the row is clicked.
		const row = vscode.page.locator('.quick-input-widget .monaco-list-row.focused');

		await expect(row).toContainText('Transformer.jolt.json');
		await row.click();

		await expect(vscode.page.locator('.editor-instance .view-lines', { hasText: 'walkthrough.input.json' })).toBeVisible({ timeout: 30000 });
	} finally {
		await vscode.closeAllEditors();
		fs.rmSync(inputs, { recursive: true, force: true });
	}
});

test('a walkthrough step\'s Learn more link shows its page beside it', async ({ vscode }) => {
	await vscode.closeAllEditors();
	await vscode.runCommand('Jolt: Get Started with Jolt');

	const walkthrough = vscode.page.locator('.gettingStartedContainer');

	await walkthrough.getByText('Check every transformer', { exact: true }).first().click();
	await walkthrough.getByText('Learn more', { exact: true }).filter({ visible: true }).click();

	await expect(vscode.page.locator('.tab', { hasText: 'Preview validateWorkspace.md' })).toBeVisible();

	// Neither the preview nor the walkthrough passes keys on to the Command Palette, so their tabs are closed directly.
	for (const name of ['Preview validateWorkspace.md', 'Welcome']) {
		const tab = vscode.page.locator('.tab', { hasText: name });

		await tab.hover();
		await tab.locator('.tab-actions .action-label').click();
		await expect(tab).toHaveCount(0);
	}
});

test('the walkthrough\'s Try Refactorings button opens a sample with the Refactor menu on it', async ({ vscode }) => {
	await vscode.closeAllEditors();
	await vscode.runCommand('Jolt: Get Started with Jolt');

	const walkthrough = vscode.page.locator('.gettingStartedContainer');

	await walkthrough.getByText('Write and reshape expressions', { exact: true }).first().click();
	await walkthrough.getByRole('button', { name: 'Try Refactorings' }).click();

	await expect(vscode.page.locator('.action-widget .monaco-list-row', { hasText: 'Convert to pipe into \'#toUpperCase\'' })).toBeVisible();
	await vscode.page.keyboard.press('Escape');

	// The message is short enough to be shown whole, and offers the steps beside the sample. It's found by its text, as
	// the language server may have been starting (e.g. when this test runs first), which another toast shows.
	const message = 'This sample has a place to try each refactoring. Press Ctrl+Shift+R to see them.';
	const toast = vscode.page.locator('.notifications-toasts .notification-toast', { hasText: message });

	await expect(toast).toContainText(message);
	await toast.getByRole('button', { name: 'Show How' }).click();

	await expect(vscode.page.locator('.tab', { hasText: 'Preview refactor.md' })).toBeVisible();

	// Neither the preview nor the walkthrough passes keys on to the Command Palette, and the walkthrough takes the focus
	// whenever it's shown again (closing the Command Palette if it's open), so their tabs are closed directly first.
	for (const name of ['Preview refactor.md', 'Welcome']) {
		const tab = vscode.page.locator('.tab', { hasText: name });

		await tab.hover();
		await tab.locator('.tab-actions .action-label').click();
		await expect(tab).toHaveCount(0);
	}

	// The sample, now the only editor, is unsaved, so it's closed without saving it.
	await expect(vscode.page.locator('.tab.active', { hasText: 'Untitled' })).toBeVisible();
	await vscode.runCommand('View: Revert and Close Editor');
	await expect(vscode.page.locator('.tab')).toHaveCount(0);
});

test.describe('Refactorings', () => {
	test('extracting a variable lets it be renamed straight away', async ({ vscode }) => {
		await vscode.openFile('Extract.jolt.json', '{\n    "a": "#trim(¦$.order.country)"\n}');

		for (let i = 0; i < '$.order.country'.length; i++) {
			await vscode.page.keyboard.press('Shift+ArrowRight');
		}

		await vscode.page.keyboard.press('Control+Shift+R');
		await vscode.page.locator('.action-widget .monaco-list-row', { hasText: 'Extract to variable' }).click();

		const rename = vscode.page.locator('.rename-box input');

		await expect(rename).toHaveValue('country');
		await rename.fill('place');
		await vscode.page.keyboard.press('Enter');

		await expect(vscode.editor.locator('.view-lines')).toContainText('"@place": "#valueOf($.order.country)"');
		await expect(vscode.editor.locator('.view-lines')).toContainText('"a": "#trim(@place)"');
	});

	test('the Refactor menu shows why a refactoring can\'t be applied', async ({ vscode }) => {
		await vscode.openFile('Disabled.jolt.json', '{ "a": "@x?->#tr¦im()" }');
		await vscode.page.keyboard.press('Control+Shift+R');

		const row = vscode.page.locator('.action-widget .monaco-list-row', { hasText: 'Convert to nested call' });

		await expect(row).toBeVisible();
		await expect(row).toHaveClass(/disabled/);
		await vscode.page.keyboard.press('Escape');
	});
});
