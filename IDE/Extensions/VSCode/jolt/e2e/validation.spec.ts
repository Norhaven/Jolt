// Problems reported by the language server, as they appear in VS Code.
import * as fs from 'node:fs';
import * as path from 'node:path';
import { expect, test } from './vscode';

test.describe('Validation', () => {
	test('problems are underlined and listed in the Problems panel', async ({ vscode }) => {
		await vscode.openFile('Problems.jolt.json');

		await expect(vscode.editor.locator('.squiggly-error').first()).toBeVisible();

		await vscode.runCommand('View: Focus Problems (Errors, Warnings, Infos)');
		const problems = vscode.page.locator('.markers-panel .monaco-list-row');

		await expect(problems.filter({ hasText: 'JLT108' })).toBeVisible();
		await expect(problems.filter({ hasText: 'JLT562' })).toBeVisible();
	});

	test('a quick fix corrects a misspelled method', async ({ vscode }) => {
		await vscode.openFile('QuickFix.jolt.json', '{\n    "a": "#valu¦Of($.a)"\n}');
		await expect(vscode.editor.locator('.squiggly-error')).toBeVisible();

		await vscode.page.keyboard.press('Control+.');
		const action = vscode.page.locator('.action-widget .monaco-list-row', { hasText: 'Change to \'#valueOf\'' });

		await action.click();

		await expect(vscode.editor.locator('.view-lines')).toContainText('"#valueOf($.a)"');
		await expect(vscode.editor.locator('.squiggly-error')).toHaveCount(0);
	});
});

test.describe('Language status', () => {
	test('shows the validation state, the Jolt version and the methods file', async ({ vscode }) => {
		await vscode.openFile('Transformer.jolt.json');

		await vscode.page.locator('#status\\.languageStatus').click();
		const status = vscode.hover;

		await expect(status).toContainText('Jolt validation');
		await expect(status).toContainText(/Jolt \d+\.\d+/);
		await expect(status).toContainText('1 methods file');
	});

	test('validates with the Jolt library in the jolt.library.path setting', async ({ vscode }) => {
		// A copy of the included library stands in for the one that an application uses.
		const folder = path.join(vscode.workspace, 'lib');

		fs.mkdirSync(folder, { recursive: true });
		fs.copyFileSync(path.join(__dirname, '..', 'server', 'Jolt.dll'), path.join(folder, 'Jolt.dll'));

		try {
			await vscode.setWorkspaceSettings({ 'jolt.library.path': '${workspaceFolder}/lib' });
			await vscode.openFile('Transformer.jolt.json');

			await expect(async () => {
				await vscode.page.keyboard.press('Escape');
				await vscode.page.locator('#status\\.languageStatus').click();
				// The temporary folder may be written in its short (8.3) form or with another drive letter case, so only
				// the end of the path is compared.
				await expect(vscode.hover).toContainText(path.join(path.basename(vscode.workspace), 'lib', 'Jolt.dll'), { timeout: 2000 });
			}).toPass({ timeout: 30000 });

			await expect(vscode.hover).toContainText('Validating and previewing with');
			await expect(vscode.hover).toContainText('Use Included');

			// Validation still works with it.
			await vscode.openFile('Problems.jolt.json');
			await expect(vscode.editor.locator('.squiggly-error').first()).toBeVisible();
		} finally {
			await vscode.setWorkspaceSettings({});
		}

		// Going back to the included library restarts the server, without an error about the settings change being sent
		// to the server that's being replaced.
		await expect(async () => {
			await vscode.page.keyboard.press('Escape');
			await vscode.page.locator('#status\\.languageStatus').click();
			await expect(vscode.hover).toContainText('Validating with Jolt', { timeout: 2000 });
			await expect(vscode.hover).not.toContainText('Validating and previewing with', { timeout: 2000 });
		}).toPass({ timeout: 30000 });
		await vscode.page.keyboard.press('Escape');
		await expect(vscode.page.locator('.notifications-toasts', { hasText: 'didChangeConfiguration' })).toHaveCount(0);
	});

	test('points out when the projects use another Jolt version', async ({ vscode }) => {
		// The project is written in the workspace folder, which is already watched. On Linux, a file written straight
		// away in a new folder can be missed by VS Code's file watcher, which isn't watching that folder yet.
		const project = path.join(vscode.workspace, 'App.csproj');

		fs.writeFileSync(project, '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Jolt" Version="2.5.0" /></ItemGroup></Project>');

		try {
			await vscode.openFile('Transformer.jolt.json');
			await expect(vscode.page.locator('.notifications-toasts')).toContainText('Your projects use Jolt 2.5.0', { timeout: 30000 });

			await vscode.page.locator('#status\\.languageStatus').click();
			await expect(vscode.hover).toContainText('(projects use 2.5.0)');
			await expect(vscode.hover).toContainText('Show Project');
		} finally {
			fs.rmSync(project, { force: true });
		}
	});

	test('finds a project written straight away in a new folder', async ({ vscode }) => {
		// As "dotnet new console -o App" does. On Linux, VS Code's file watcher can miss the project, which isn't watched
		// for until its folder is, so the projects are looked for again when a folder is created. The version differs
		// from the test above's, whose warning is only shown once.
		const folder = path.join(vscode.workspace, 'NewApp');

		fs.mkdirSync(folder, { recursive: true });
		fs.writeFileSync(path.join(folder, 'NewApp.csproj'), '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Jolt" Version="2.5.1" /></ItemGroup></Project>');

		try {
			await vscode.openFile('Transformer.jolt.json');

			await expect(async () => {
				await vscode.page.keyboard.press('Escape');
				await vscode.page.locator('#status\\.languageStatus').click();
				// The test above's project may not have been found to be removed yet, and is then listed too.
				await expect(vscode.hover).toContainText(/projects use [^)]*2\.5\.1/, { timeout: 2000 });
			}).toPass({ timeout: 30000 });
		} finally {
			fs.rmSync(folder, { recursive: true, force: true });
		}
	});
});

test.describe('Commands', () => {
	test('Show Language Server Output opens its log', async ({ vscode }) => {
		await vscode.openFile('Transformer.jolt.json');
		await vscode.runCommand('Jolt: Show Language Server Output');

		await expect(vscode.page.locator('.panel .monaco-select-box, .panel select').first()).toHaveValue(/Jolt Language Server/);
	});
});
