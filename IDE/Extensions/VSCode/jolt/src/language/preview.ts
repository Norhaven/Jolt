import { parse, ParseError } from 'jsonc-parser';
import { describeSlowest, EvaluationSummary, SlowExpression } from './evaluations';
import { getQualifiedName, LibraryMethod, libraryMethods, resolveMethod } from './library';

/**
 * The file name ending of transformers, whose name before it (the prefix) names the folder of their preview inputs.
 * New transformers are created with it.
 */
export const transformerSuffix = '.jolt.json';

/**
 * The file name ending of transformers written as JSONC, which may have comments.
 */
export const jsoncTransformerSuffix = '.jolt.jsonc';

/**
 * The file name endings of transformers, longest first so that a name is matched with the whole of its ending.
 */
export const transformerSuffixes: readonly string[] = [jsoncTransformerSuffix, transformerSuffix];

/**
 * A glob matching transformers of either kind, e.g. orders.jolt.json and orders.jolt.jsonc.
 */
export const transformerGlob = '**/*.{jolt.json,jolt.jsonc}';

/**
 * Describes the transformer files, for messages, e.g. "a .jolt.json or .jolt.jsonc file".
 */
export const transformerFileDescription = `${transformerSuffix} or ${jsoncTransformerSuffix}`;

/**
 * The file name ending of preview input files, e.g. .jolt/orders/multi-item-order.input.json for orders.jolt.json.
 */
export const inputSuffix = '.input.json';

/**
 * The file name ending of preview input files written as JSONC, which may have comments.
 */
export const jsoncInputSuffix = '.input.jsonc';

/**
 * The file name endings of preview input files, longest first.
 */
export const inputSuffixes: readonly string[] = [jsoncInputSuffix, inputSuffix];

/**
 * The file name ending of the output expected from a preview input file, kept beside it, e.g.
 * .jolt/orders/multi-item-order.expected.json for .jolt/orders/multi-item-order.input.json.
 */
export const expectedSuffix = '.expected.json';

/**
 * The file name ending of the output expected from a JSONC preview input file, e.g. multi-item-order.expected.jsonc
 * for multi-item-order.input.jsonc.
 */
export const jsoncExpectedSuffix = '.expected.jsonc';

/**
 * The file name endings of expected outputs, longest first.
 */
export const expectedSuffixes: readonly string[] = [jsoncExpectedSuffix, expectedSuffix];

/**
 * A glob, under a .jolt folder, matching the input files of either kind.
 */
export const inputFileGlob = '*.{input.json,input.jsonc}';

/**
 * A glob, under a .jolt folder, matching the expected outputs of either kind.
 */
export const expectedFileGlob = '*.{expected.json,expected.jsonc}';

/**
 * The file name endings that files created by the extension are given, which are those of JSONC (.jolt.jsonc,
 * .input.jsonc and .expected.jsonc) when the jolt.files.createAsJsonc setting is on.
 */
export interface NewFileSuffixes {
	transformer: string;
	input: string;
}

/**
 * Gets the file name endings for new files, as JSONC or as JSON.
 */
export function getNewFileSuffixes(asJsonc: boolean): NewFileSuffixes {
	return asJsonc
		? { transformer: jsoncTransformerSuffix, input: jsoncInputSuffix }
		: { transformer: transformerSuffix, input: inputSuffix };
}

/**
 * Gets whether a file name is that of an expected output (.expected.json or .expected.jsonc).
 */
export function isExpectedFileName(fileName: string): boolean {
	const lower = fileName.toLowerCase();

	return expectedSuffixes.some(x => lower.endsWith(x));
}

/**
 * The folder, next to a transformer, that holds a folder of preview inputs for each transformer (along with the
 * methods.json file that describes custom methods).
 */
export const inputsRootFolder = '.jolt';

/** The outcome of running a transformer with the language server's "jolt/transform" request. */
export type TransformOutcome = 'success' | 'skipped' | 'inputRequired' | 'invalidInput' | 'error' | 'timedOut';

export interface TransformError {
	code?: string;
	message: string;
	innerErrors?: TransformError[];
}

export interface TransformResult {
	outcome: TransformOutcome;
	output?: string;
	error?: TransformError;
	transformerErrorCount?: number;
	warnings?: string[];
	elapsedMilliseconds?: number;
	/** What each expression evaluated to and how long it took, when they were asked for. */
	evaluations?: EvaluationSummary[];
	/** Whether some expressions were left out of the evaluations, since there were too many. */
	evaluationsTruncated?: boolean;
}

/**
 * Gets a transformer's prefix (e.g. "orders" for orders.jolt.json), or undefined when it isn't named as a transformer.
 */
export function getTransformerPrefix(fileName: string): string | undefined {
	const suffix = getTransformerSuffix(fileName);

	if (suffix === undefined || fileName.length === suffix.length) {
		return undefined;
	}

	return fileName.substring(0, fileName.length - suffix.length);
}

/**
 * Gets the transformer file name ending (.jolt.json or .jolt.jsonc) that a file name has, or undefined when it has neither.
 */
export function getTransformerSuffix(fileName: string): string | undefined {
	const lower = fileName.toLowerCase();

	return transformerSuffixes.find(x => lower.endsWith(x));
}

/**
 * Gets an input file's name without its ending (e.g. "multi-item-order"), or undefined when it isn't an input file.
 */
export function getInputName(fileName: string): string | undefined {
	const lower = fileName.toLowerCase();
	const suffix = inputSuffixes.find(x => lower.endsWith(x));

	if (suffix === undefined || fileName.length === suffix.length) {
		return undefined;
	}

	return fileName.substring(0, fileName.length - suffix.length);
}

/**
 * Gets the file name of the output expected from an input file, e.g. "multi-item-order.expected.json" for
 * "multi-item-order.input.json", or undefined when it isn't an input file. An input file written as JSONC
 * (.input.jsonc) has its expected output written as JSONC too (.expected.jsonc).
 */
export function getExpectedFileName(inputFileName: string): string | undefined {
	const name = getInputName(inputFileName);

	if (name === undefined) {
		return undefined;
	}

	return name + (inputFileName.toLowerCase().endsWith(jsoncInputSuffix) ? jsoncExpectedSuffix : expectedSuffix);
}

/**
 * How a transformer's output compares with the output expected from its input file: the same JSON, different JSON,
 * or an expected file that isn't valid JSON (so it can't be compared).
 */
export type ExpectedComparison = 'matches' | 'differs' | 'invalid';

/**
 * Compares a transformer's output with the text of its expected output file as JSON, so that formatting and the order
 * of properties don't matter, and numbers are compared by value (1 matches 1.0).
 */
export function compareWithExpected(expectedText: string, output: string): ExpectedComparison {
	const expected = parseJson(expectedText);

	if (!expected.isValid) {
		return 'invalid';
	}

	const actual = parseJson(output);

	return actual.isValid && jsonEquals(expected.value, actual.value) ? 'matches' : 'differs';
}

function parseJson(text: string): { isValid: true; value: unknown } | { isValid: false } {
	const errors: ParseError[] = [];
	const value: unknown = parse(text, errors, { allowTrailingComma: true });

	// An empty file parses as undefined without an error, but it has no JSON to compare.
	return errors.length === 0 && value !== undefined ? { isValid: true, value } : { isValid: false };
}

function jsonEquals(expected: unknown, actual: unknown): boolean {
	if (Array.isArray(expected)) {
		return Array.isArray(actual) && expected.length === actual.length && expected.every((x, i) => jsonEquals(x, actual[i]));
	}

	if (typeof expected === 'object' && expected !== null) {
		if (typeof actual !== 'object' || actual === null || Array.isArray(actual)) {
			return false;
		}

		const expectedKeys = Object.keys(expected);
		const actualObject = actual as Record<string, unknown>;

		return expectedKeys.length === Object.keys(actualObject).length
			&& expectedKeys.every(x => Object.hasOwn(actualObject, x) && jsonEquals((expected as Record<string, unknown>)[x], actualObject[x]));
	}

	return expected === actual;
}

/**
 * Gets the name to create an input file with from what was typed, which may include the file name's ending.
 */
export function normalizeInputName(typed: string): string {
	const name = typed.trim();

	return getInputName(name) ?? name;
}

const invalidFileNameCharacters = /[<>:"/\\|?*\u0000-\u001f]/;
const reservedFileNames = /^(con|prn|aux|nul|com[0-9]|lpt[0-9])$/i;

/**
 * Checks a typed input name, returning why it can't be used, or undefined when it can.
 */
export function validateInputName(typed: string, existingNames: readonly string[]): string | undefined {
	const name = normalizeInputName(typed);

	if (!name) {
		return 'Enter a name for the input file, e.g. multi-item-order.';
	}

	if (invalidFileNameCharacters.test(name)) {
		return 'The name can\'t contain any of these characters: < > : " / \\ | ? *';
	}

	if (name.endsWith('.') || reservedFileNames.test(name)) {
		return `"${name}" can't be used as a file name.`;
	}

	// File names are compared without case, since they can't differ only by case on Windows or macOS.
	if (existingNames.some(x => x.toLowerCase() === name.toLowerCase())) {
		return `An input named "${name}" already exists.`;
	}

	return undefined;
}

/**
 * Gets the names of the methods that a transformer calls, as they're written (qualified by a namespace, when they are),
 * in the order that they're first called.
 */
export function getCalledMethodNames(transformerText: string): string[] {
	const names = new Set<string>();

	for (const match of transformerText.matchAll(/#([A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)*)\s*\(/g)) {
		names.add(match[1]);
	}

	return [...names];
}

/**
 * Gets the qualified names (e.g. "acme.reverse") of the custom methods that a transformer calls, given the qualified
 * names of those available to it, in the order that they're first called. A call by a name alone is to the method that
 * Jolt resolves it to, so it's to none of them when a standard library method has the name.
 */
export function getCalledCustomMethods(transformerText: string, customMethods: readonly string[]): string[] {
	const custom = customMethods.map((x): LibraryMethod => {
		const separator = x.lastIndexOf('.');

		return {
			name: x.slice(separator + 1),
			...(separator > 0 ? { namespace: x.slice(0, separator) } : {}),
			validOn: ['propertyValue'],
			isValueGenerator: false,
			isUnsafe: false,
			parameters: [],
			source: ''
		};
	});
	const methods = [...libraryMethods, ...custom];
	const called = getCalledMethodNames(transformerText)
		.map(x => resolveMethod(methods, x))
		.filter((x): x is LibraryMethod => x !== undefined && x.source !== undefined)
		.map(getQualifiedName);

	return [...new Set(called)];
}

/**
 * Creates the text of a new input file, with a mock for each of the given custom methods to fill in, along with the
 * offset of the empty "input" object's contents, where the source document goes.
 */
export function createInputTemplate(mockedMethodNames: readonly string[], eol = '\n'): { text: string; inputOffset: number } {
	const indent = '    ';
	const before = `{${eol}${indent}"input": {`;
	const mocks = mockedMethodNames.length === 0
		? '{}'
		: `{${eol}${mockedMethodNames.map(x => `${indent}${indent}${JSON.stringify(x)}: { "returns": null }`).join(`,${eol}`)}${eol}${indent}}`;

	return {
		text: `${before}},${eol}${indent}"mocks": ${mocks}${eol}}${eol}`,
		inputOffset: before.length
	};
}

/** A code lens shown at the top of a preview document, which runs one of the preview's input commands. */
export interface PreviewLens {
	readonly title: string;
	readonly tooltip: string;
	readonly action: 'choose' | 'open' | 'create' | 'saveExpected' | 'compareExpected' | 'openExpected';
}

/**
 * What's known about the output expected from the preview's input file, for its lenses: whether the latest run has an
 * output (to compare, or to save as the expected one), whether there's an expected file, and if there's both, how they
 * compare.
 */
export interface ExpectedLensState {
	readonly hasOutput: boolean;
	readonly hasExpected: boolean;
	readonly comparison?: ExpectedComparison;
}

/**
 * Gets the code lenses for a preview that's running against the given input file, out of the given number of input
 * files that the transformer has: switching to another of them (or opening the only one), creating a new one, and
 * saving or comparing with the output expected from it.
 */
export function getPreviewLenses(inputName: string | undefined, inputCount: number, expected?: ExpectedLensState): PreviewLens[] {
	if (inputName === undefined) {
		return [];
	}

	const input: PreviewLens = inputCount > 1
		? { title: `$(list-selection) Input: ${inputName} $(chevron-down)`, tooltip: `Choose another of this transformer's ${inputCount} input files`, action: 'choose' }
		: { title: `$(go-to-file) Input: ${inputName}`, tooltip: 'Open the input file', action: 'open' };

	return [
		input,
		{ title: '$(add) New Input File', tooltip: 'Create another input file for this transformer and preview it', action: 'create' },
		...getExpectedLenses(expected)
	];
}

function getExpectedLenses(expected: ExpectedLensState | undefined): PreviewLens[] {
	if (!expected) {
		return [];
	}

	if (!expected.hasExpected) {
		return expected.hasOutput
			? [{ title: '$(save) Save as Expected', tooltip: 'Save this output as the one expected from this input file, to be told when it changes', action: 'saveExpected' }]
			: [];
	}

	switch (expected.hasOutput ? expected.comparison : undefined) {
		case undefined:
			// The expected output is only compared with a successful run.
			return [{ title: '$(file) Expected Output', tooltip: 'Open the output expected from this input file', action: 'openExpected' }];
		case 'matches':
			return [{ title: '$(pass) Matches Expected', tooltip: 'The output is the one expected from this input file. Open the expected output', action: 'openExpected' }];
		case 'differs':
			return [
				{ title: '$(diff) Differs from Expected', tooltip: 'Compare the output with the one expected from this input file', action: 'compareExpected' },
				{ title: '$(save) Update Expected', tooltip: 'Replace the expected output with this one', action: 'saveExpected' }
			];
		case 'invalid':
			return [{ title: '$(warning) Expected Output Isn\'t Valid JSON', tooltip: 'Open the expected output to fix it', action: 'openExpected' }];
	}
}

/** What the preview document shows, besides a transform result. */
export type PreviewState =
	| { kind: 'noInput' }
	| { kind: 'validationDisabled' }
	| { kind: 'serverStarting' }
	| { kind: 'serverFailed'; message: string }
	| { kind: 'running' }
	| { kind: 'result'; result: TransformResult };

export interface PreviewContent {
	/** The input file shown in the header, e.g. ".jolt/orders/multi-item-order.input.json". */
	inputPath?: string;
	state: PreviewState;
	/** The output of the last successful run, shown when the latest run has no output of its own. */
	lastOutput?: string;
	/** Whether the preview shows code lenses, which get a blank line below them to stand out. */
	hasLenses?: boolean;
	/** How the output of a successful run compares with the expected output file, and that file's path. */
	expected?: { comparison: ExpectedComparison; path: string };
	/** The expressions that took the most time of their own in the latest run, slowest first. */
	slowest?: SlowExpression[];
}

/**
 * The line that a preview's code lenses are shown above. It's left blank, so that the lenses have space below them.
 */
export const previewLensLine = 0;

/**
 * Renders the preview document: comments describing the run (or why it didn't happen), followed by the output.
 */
export function renderPreview(content: PreviewContent, eol = '\n'): string {
	const comments: string[] = [];
	const state = content.state;
	let output: string | undefined;

	if (content.inputPath) {
		comments.push(`Input: ${content.inputPath}`);
	}

	switch (state.kind) {
		case 'noInput':
			comments.push(
				'No input file is chosen for this transformer.',
				'Use "Jolt: Choose Preview Input" (the list button above) to choose one or create one.');
			break;
		case 'validationDisabled':
			comments.push(
				'The preview runs transformers with the Jolt language server, which only runs while validation is turned on.',
				'Turn on the "jolt.validation.enabled" setting to see the output.');
			break;
		case 'serverStarting':
			comments.push('Starting the Jolt language server...');
			break;
		case 'serverFailed':
			comments.push(`The Jolt language server isn't running: ${state.message}`);
			break;
		case 'running':
			comments.push('Running the transformer...');
			break;
		case 'result':
			output = describeResult(state.result, comments);

			if (state.result.outcome === 'success' && content.expected) {
				comments.push(describeExpected(content.expected.comparison, content.expected.path));
			}

			comments.push(...describeSlowest(content.slowest ?? []));
			break;
	}

	if (output === undefined && content.lastOutput !== undefined) {
		comments.push('Showing the output from the last successful run.');
		output = content.lastOutput;
	}

	const lensSpace = content.hasLenses ? new Array<string>(previewLensLine + 1).fill('') : [];
	const header = comments.flatMap(x => x.split(/\r?\n/)).map(x => `// ${x}`.trimEnd());

	return [...lensSpace, ...header, ...(output === undefined ? [] : [output])].join(eol) + eol;
}

function describeResult(result: TransformResult, comments: string[]): string | undefined {
	switch (result.outcome) {
		case 'success':
			comments.push(`Ran in ${formatElapsed(result.elapsedMilliseconds)}.`);
			break;
		case 'skipped': {
			const count = result.transformerErrorCount ?? 0;

			comments.push(`Not run, since the transformer has ${count === 1 ? '1 error' : `${count} errors`}. See the Problems panel.`);
			break;
		}
		case 'invalidInput':
		case 'timedOut':
		case 'inputRequired':
			comments.push(result.error?.message ?? 'The transformer couldn\'t be run.');
			break;
		case 'error':
			comments.push(`Error: ${formatError(result.error)}`);

			for (const inner of result.error?.innerErrors ?? []) {
				comments.push(`  Caused by: ${formatError(inner)}`);
			}
			break;
	}

	for (const warning of result.warnings ?? []) {
		comments.push(`Warning: ${warning}`);
	}

	return result.outcome === 'success' ? result.output ?? 'null' : undefined;
}

function describeExpected(comparison: ExpectedComparison, path: string): string {
	switch (comparison) {
		case 'matches':
			return `Matches the expected output in ${path}.`;
		case 'differs':
			return `Differs from the expected output in ${path}. Use "Differs from Expected" above to compare them.`;
		case 'invalid':
			return `The expected output in ${path} isn't valid JSON, so it can't be compared.`;
	}
}

function formatError(error: TransformError | undefined): string {
	if (!error) {
		return 'The transformer couldn\'t be run.';
	}

	return error.code ? `${error.message} (${error.code})` : error.message;
}

function formatElapsed(milliseconds: number | undefined): string {
	if (milliseconds === undefined) {
		return 'an unknown time';
	}

	return milliseconds < 1 ? 'under 1 ms' : `${Math.round(milliseconds)} ms`;
}
