import { getTransformerPrefix, inputSuffix } from './preview';

/** The name of the sample input file created with a new transformer. */
export const sampleInputName = 'example';

const invalidFileNameCharacters = /[<>:"/\\|?*\u0000-\u001f]/;
const reservedFileNames = /^(con|prn|aux|nul|com[0-9]|lpt[0-9])$/i;

/**
 * Gets a new transformer's name from what was typed, without the .jolt.json, .jolt.jsonc (or .json) that may have been
 * typed too.
 */
export function normalizeTransformerName(typed: string): string {
	return typed.trim().replace(/\.jolt\.jsonc?$/i, '').replace(/\.json$/i, '').trim();
}

/**
 * Checks a typed transformer name, returning why it can't be used, or undefined when it can. The existing names are
 * the files already in the folder.
 */
export function validateTransformerName(typed: string, existingFileNames: readonly string[]): string | undefined {
	const name = normalizeTransformerName(typed);

	if (!name) {
		return 'Enter a name for the transformer, e.g. orders.';
	}

	if (invalidFileNameCharacters.test(name)) {
		return 'The name can\'t contain any of these characters: < > : " / \\ | ? *';
	}

	if (name.endsWith('.') || reservedFileNames.test(name)) {
		return `"${name}" can't be used as a file name.`;
	}

	// A .jolt.json and a .jolt.jsonc transformer of the same name would share their preview inputs and their name.
	const existing = existingFileNames.find(x => getTransformerPrefix(x)?.toLowerCase() === name.toLowerCase());

	if (existing !== undefined) {
		return `${existing} already exists in this folder.`;
	}

	return undefined;
}

/**
 * The files of a new transformer: the transformer itself, and a sample input file for previewing it, which together
 * show the main parts of Jolt (paths, methods, pipes, variables, and loops). The input file is named with the given
 * ending (.input.json, or .input.jsonc when new files are created as JSONC).
 */
export function createTransformerFiles(eol = '\n', inputFileSuffix = inputSuffix): { transformer: string; input: string; inputFileName: string } {
	const transformer = {
		customer: '#valueOf($.customer.name)->#toUpperCase()',
		'@items': '#valueOf($.order.items)',
		itemCount: '#length(@items)',
		'#foreach(@item in @items) into \'lines\'': [
			{
				sku: '@item.sku',
				total: '@item.price * @item.quantity'
			}
		]
	};
	const input = {
		input: {
			customer: { name: 'Ada Lovelace' },
			order: {
				items: [
					{ sku: 'A-100', price: 12.5, quantity: 2 },
					{ sku: 'B-200', price: 4, quantity: 1 }
				]
			}
		},
		mocks: {}
	};
	const format = (value: unknown) => JSON.stringify(value, undefined, 4).replace(/\n/g, eol) + eol;

	return { transformer: format(transformer), input: format(input), inputFileName: sampleInputName + inputFileSuffix };
}
