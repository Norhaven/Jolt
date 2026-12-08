import * as vscode from 'vscode';
import { CustomMethodsService } from './customMethodsService';
import { methodsFileName } from './language/customMethods';
import { getQualifiedName, libraryMethods } from './language/library';
import { addToExistingMethodsFile, createMethodsFileText, findUnlistedNames, TransformerToDescribe } from './language/methodsFileTemplate';
import { transformerGlob } from './language/preview';
import { chooseFolder } from './newTransformer';
import { markWalkthroughProgress } from './walkthroughProgress';

export const createMethodsFileCommand = 'jolt.createMethodsFile';

/** Folders that hold copies of files or dependencies, rather than the workspace's own transformers. */
const excludedFolders = '**/{node_modules,bin,obj,.git}/**';

/**
 * Creates a .jolt/methods.json file in a folder, listing the custom methods and transformers that the transformers in
 * and below the folder use but no methods file lists yet, each method with parameters inferred from a call to it. When
 * the folder already has one, the names missing from it are added instead. The command may be given the folder.
 */
export function registerCreateMethodsFileCommand(methods: CustomMethodsService): vscode.Disposable {
	return vscode.commands.registerCommand(createMethodsFileCommand, async (target?: vscode.Uri) => {
		const folder = await chooseFolder(target, 'Choose the folder whose transformers the methods file describes', 'Create Methods File Here');

		if (!folder) {
			return undefined;
		}

		const methodsUri = vscode.Uri.joinPath(folder, methodsFileName);
		const where = vscode.workspace.asRelativePath(folder);
		const names = await vscode.window.withProgress(
			{ location: vscode.ProgressLocation.Window, title: 'Finding the custom methods that transformers use' },
			async () => findUnlistedNames(await describeTransformers(folder, methods), new Set(libraryMethods.map(x => x.name))));
		const counted = describeCounts(names.methods.length, names.transformers.length);

		if (await exists(methodsUri)) {
			const document = await vscode.workspace.openTextDocument(methodsUri);

			const newText = addToExistingMethodsFile(document.getText(), names);

			if (newText !== document.getText()) {
				if (newText === undefined) {
					await vscode.window.showTextDocument(document);
					void vscode.window.showErrorMessage(`${vscode.workspace.asRelativePath(methodsUri)} contains invalid JSON, so the transformers' methods can't be added to it.`);
					return methodsUri;
				}

				const edit = new vscode.WorkspaceEdit();

				edit.replace(methodsUri, new vscode.Range(document.positionAt(0), document.positionAt(document.getText().length)), newText);
				await vscode.workspace.applyEdit(edit);
				void vscode.window.showInformationMessage(`Added the custom methods and transformers that transformers in ${where} use to its methods file. Describe each new method, so that hover and completions can explain it, and save the file.`);
			} else {
				void vscode.window.showInformationMessage(`The methods file in ${where} already lists every custom method and transformer that the transformers there use.`);
			}

			await vscode.window.showTextDocument(document);
			markWalkthroughProgress('createdMethodsFile');

			return methodsUri;
		}

		const eol = vscode.workspace.getConfiguration('files', folder).get<string>('eol') === '\r\n' ? '\r\n' : '\n';
		const { text, cursorOffset } = createMethodsFileText(names, eol);

		await vscode.workspace.fs.createDirectory(vscode.Uri.joinPath(methodsUri, '..'));
		await vscode.workspace.fs.writeFile(methodsUri, new TextEncoder().encode(text));

		const document = await vscode.workspace.openTextDocument(methodsUri);
		const cursor = document.positionAt(cursorOffset);

		await vscode.window.showTextDocument(document, { selection: new vscode.Range(cursor, cursor) });
		markWalkthroughProgress('createdMethodsFile');
		void vscode.window.showInformationMessage(names.methods.length > 0 || names.transformers.length > 0
			? `Listed ${counted} that transformers in ${where} use. Describe each method, so that hover and completions can explain it.`
			: `No transformers in ${where} use custom methods yet. Add your application's methods to "methods", or use the quick fix on a method that's reported as unknown.`);

		return methodsUri;
	});
}

/** Reads the transformers in and below a folder, along with the names that the methods files applying to them list. */
async function describeTransformers(folder: vscode.Uri, methods: CustomMethodsService): Promise<TransformerToDescribe[]> {
	const files = await vscode.workspace.findFiles(new vscode.RelativePattern(folder, transformerGlob), excludedFolders);
	const decoder = new TextDecoder();
	const transformers: TransformerToDescribe[] = [];

	for (const uri of files) {
		const open = vscode.workspace.textDocuments.find(x => x.uri.toString() === uri.toString());
		let text: string;

		try {
			text = open?.getText() ?? decoder.decode(await vscode.workspace.fs.readFile(uri));
		} catch {
			continue;
		}

		const context = await methods.getContextFor({ uri });

		transformers.push({
			text,
			// A method in a namespace is called by its name alone or by its qualified name.
			listedMethods: new Set(context?.methods?.flatMap(x => x.namespace ? [x.name, getQualifiedName(x)] : [x.name]) ?? []),
			listedTransformers: new Set(context?.transformers ?? [])
		});
	}

	return transformers;
}

function describeCounts(methodCount: number, transformerCount: number): string {
	const parts = [
		methodCount > 0 ? `${methodCount} custom ${methodCount === 1 ? 'method' : 'methods'}` : undefined,
		transformerCount > 0 ? `${transformerCount} ${transformerCount === 1 ? 'transformer' : 'transformers'}` : undefined
	];

	return parts.filter(x => x !== undefined).join(' and ');
}

async function exists(uri: vscode.Uri): Promise<boolean> {
	try {
		await vscode.workspace.fs.stat(uri);
		return true;
	} catch {
		return false;
	}
}
