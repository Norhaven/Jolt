import * as vscode from 'vscode';
import { getNewFileSuffixes, NewFileSuffixes } from './language/preview';

/** The setting that creates new transformers and input files as JSONC (.jolt.jsonc and .input.jsonc). */
export const createAsJsoncSetting = 'jolt.files.createAsJsonc';

/**
 * Gets the file name endings that the extension gives the transformers and input files it creates, as the
 * jolt.files.createAsJsonc setting chooses for the given folder. Expected outputs follow their input file's ending.
 */
export function getNewFileSuffixesFor(scope?: vscode.Uri): NewFileSuffixes {
	return getNewFileSuffixes(vscode.workspace.getConfiguration(undefined, scope).get<boolean>(createAsJsoncSetting, false));
}
