import * as vscode from 'vscode';

/**
 * Shows one of the Get Started walkthrough's pages (e.g. "preview" for walkthrough/preview.md) beside the current
 * editor. The walkthrough only shows a step's page when it's wide enough for a second column, so each step links to
 * its page with this command, as a page can't be reached otherwise.
 */
export const showWalkthroughPageCommand = 'jolt.showWalkthroughPage';

const pageName = /^[A-Za-z][\w-]*$/;

export function registerWalkthroughPageCommand(extensionUri: vscode.Uri): vscode.Disposable {
	return vscode.commands.registerCommand(showWalkthroughPageCommand, async (page?: unknown) => {
		// The name comes from a link, so it's only ever a page's name, never a path.
		if (typeof page !== 'string' || !pageName.test(page)) {
			void vscode.window.showErrorMessage('The walkthrough page to show wasn\'t given.');
			return;
		}

		await vscode.commands.executeCommand('markdown.showPreviewToSide', vscode.Uri.joinPath(extensionUri, 'walkthrough', `${page}.md`));
	});
}
