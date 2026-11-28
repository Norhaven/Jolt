import * as vscode from 'vscode';
import { createTransformerFiles, normalizeTransformerName, validateTransformerName } from './language/newTransformer';
import { inputsRootFolder } from './language/preview';
import { getNewFileSuffixesFor } from './newFiles';
import { openPreviewCommand } from './preview';
import { markWalkthroughProgress } from './walkthroughProgress';

export const newTransformerCommand = 'jolt.newTransformer';

/**
 * Creates a transformer, along with a sample input file in its .jolt folder, and opens it with its preview. The
 * folder is the one chosen in the Explorer, or that of the current file, or else a workspace folder. The command may
 * also be given the folder and the name (e.g. by a walkthrough or a test), which skips asking for them.
 */
export function registerNewTransformerCommand(): vscode.Disposable {
	return vscode.commands.registerCommand(newTransformerCommand, async (target?: vscode.Uri, name?: string) => {
		const folder = await chooseFolder(target, 'Choose the folder to create the transformer in', 'Create Transformer Here');

		if (!folder) {
			return undefined;
		}

		const existing = await listFileNames(folder);
		const typed = name ?? await vscode.window.showInputBox({
			title: 'New Jolt Transformer',
			prompt: `Name the transformer, which is created in ${vscode.workspace.asRelativePath(folder)} with a sample input file to preview it with.`,
			placeHolder: 'e.g. orders',
			validateInput: value => validateTransformerName(value, existing)
		});

		if (typed === undefined) {
			return undefined;
		}

		const problem = validateTransformerName(typed, existing);

		if (problem) {
			void vscode.window.showErrorMessage(problem);
			return undefined;
		}

		const transformerName = normalizeTransformerName(typed);
		const suffixes = getNewFileSuffixesFor(folder);
		const transformerUri = vscode.Uri.joinPath(folder, transformerName + suffixes.transformer);
		const files = createTransformerFiles(undefined, suffixes.input);
		const inputUri = vscode.Uri.joinPath(folder, inputsRootFolder, transformerName, files.inputFileName);
		const encoder = new TextEncoder();

		await vscode.workspace.fs.writeFile(transformerUri, encoder.encode(files.transformer));

		// An input file left from an earlier transformer of the same name is kept.
		if (!await exists(inputUri)) {
			await vscode.workspace.fs.createDirectory(vscode.Uri.joinPath(inputUri, '..'));
			await vscode.workspace.fs.writeFile(inputUri, encoder.encode(files.input));
		}

		await vscode.window.showTextDocument(transformerUri);
		markWalkthroughProgress('createdTransformer');
		await vscode.commands.executeCommand(openPreviewCommand, transformerUri);

		return transformerUri;
	});
}

/**
 * Chooses the folder for a new file: the one chosen in the Explorer (or the folder of the file chosen), or that of the
 * current file, or else a workspace folder, asking which when there are several, or for any folder when there are none.
 */
export async function chooseFolder(target: vscode.Uri | undefined, placeHolder: string, openLabel: string): Promise<vscode.Uri | undefined> {
	const chosen = target ?? vscode.window.activeTextEditor?.document.uri;

	if (chosen && chosen.scheme === 'file') {
		try {
			const stat = await vscode.workspace.fs.stat(chosen);

			return stat.type & vscode.FileType.Directory ? chosen : vscode.Uri.joinPath(chosen, '..');
		} catch {
			// A file that no longer exists falls back to a workspace folder.
		}
	}

	const folders = vscode.workspace.workspaceFolders ?? [];

	if (folders.length === 1) {
		return folders[0].uri;
	}

	if (folders.length > 1) {
		return (await vscode.window.showWorkspaceFolderPick({ placeHolder }))?.uri;
	}

	const picked = await vscode.window.showOpenDialog({ canSelectFolders: true, canSelectFiles: false, openLabel });

	return picked?.[0];
}

async function listFileNames(folder: vscode.Uri): Promise<string[]> {
	try {
		return (await vscode.workspace.fs.readDirectory(folder)).map(([name]) => name);
	} catch {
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
