import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import {
	compareWithExpected,
	createInputTemplate,
	getExpectedFileName,
	getCalledCustomMethods,
	getCalledMethodNames,
	getInputName,
	getNewFileSuffixes,
	getPreviewLenses,
	getTransformerPrefix,
	isExpectedFileName,
	normalizeInputName,
	previewLensLine,
	renderPreview,
	validateInputName
} from '../language/preview';

test('a transformer\'s prefix is its file name without the transformer ending', () => {
	assert.equal(getTransformerPrefix('orders.jolt.json'), 'orders');
	assert.equal(getTransformerPrefix('orders.v2.jolt.json'), 'orders.v2');
	assert.equal(getTransformerPrefix('Orders.JOLT.JSON'), 'Orders');
	assert.equal(getTransformerPrefix('.jolt.json'), undefined);
	assert.equal(getTransformerPrefix('orders.jolt.jsonc'), 'orders');
	assert.equal(getTransformerPrefix('Orders.JOLT.JSONC'), 'Orders');
	assert.equal(getTransformerPrefix('.jolt.jsonc'), undefined);
	assert.equal(getTransformerPrefix('orders.json'), undefined);
});

test('an input file\'s name is its file name without the input ending', () => {
	assert.equal(getInputName('multi-item-order.input.json'), 'multi-item-order');
	assert.equal(getInputName('methods.json'), undefined);
	assert.equal(getInputName('.input.json'), undefined);
});

test('a typed input name may include the input ending', () => {
	assert.equal(normalizeInputName('  multi-item-order.input.json '), 'multi-item-order');
	assert.equal(normalizeInputName('multi-item-order'), 'multi-item-order');
});

test('input names must be usable as file names and not already exist', () => {
	assert.equal(validateInputName('multi-item-order', ['single-item']), undefined);
	assert.match(validateInputName('  ', [])!, /Enter a name/);
	assert.match(validateInputName('a/b', [])!, /can't contain/);
	assert.match(validateInputName('what?', [])!, /can't contain/);
	assert.match(validateInputName('trailing.', [])!, /can't be used/);
	assert.match(validateInputName('con', [])!, /can't be used/);
	assert.match(validateInputName('Single-Item.input.json', ['single-item'])!, /already exists/);
});

test('the preview\'s lenses switch inputs when there are several and always offer a new one', () => {
	assert.deepEqual(getPreviewLenses(undefined, 0), []);
	assert.deepEqual(getPreviewLenses('only', 1).map(x => x.action), ['open', 'create']);
	assert.match(getPreviewLenses('only', 1)[0].title, /Input: only/);

	const several = getPreviewLenses('second', 3);

	assert.deepEqual(several.map(x => x.action), ['choose', 'create']);
	assert.match(several[0].title, /Input: second/);
	assert.match(several[0].tooltip, /3 input files/);
});

test('a preview with lenses leaves a blank line below them', () => {
	const lines = renderPreview({ inputPath: 'a.input.json', state: { kind: 'running' }, hasLenses: true }).split('\n');

	assert.equal(previewLensLine, 0);
	assert.deepEqual(lines.slice(0, 2), ['', '// Input: a.input.json']);
	assert.equal(renderPreview({ state: { kind: 'noInput' } }).split('\n')[0].startsWith('//'), true);
});

test('called methods are found once each, piped or not', () => {
	const text = JSON.stringify({ a: '#lookupRegion($.country)', b: '#valueOf($.a)->#lookupRegion()', c: '#tagsFor ($.items, @x: @x)' });

	assert.deepEqual(getCalledMethodNames(text), ['lookupRegion', 'valueOf', 'tagsFor']);
});

test('the input template has an empty input to fill in and a mock for each method', () => {
	const empty = createInputTemplate([]);

	assert.deepEqual(JSON.parse(empty.text), { input: {}, mocks: {} });
	assert.equal(empty.text.substring(empty.inputOffset - 1, empty.inputOffset + 1), '{}');

	const withMocks = createInputTemplate(['lookupRegion', 'tagsFor'], '\r\n');

	assert.deepEqual(JSON.parse(withMocks.text), { input: {}, mocks: { lookupRegion: { returns: null }, tagsFor: { returns: null } } });
	assert.ok(!withMocks.text.replace(/\r\n/g, '').includes('\n'));
});

test('a successful run shows the input, the time taken and the output', () => {
	const text = renderPreview({
		inputPath: '.jolt/orders/multi-item-order.input.json',
		state: { kind: 'result', result: { outcome: 'success', output: '{\n  "a": 1\n}', elapsedMilliseconds: 3.4, warnings: ['Mock ignored.'] } }
	});

	assert.equal(text, [
		'// Input: .jolt/orders/multi-item-order.input.json',
		'// Ran in 3 ms.',
		'// Warning: Mock ignored.',
		'{',
		'  "a": 1',
		'}',
		''
	].join('\n'));
});

test('a failed run shows the error and its causes, with the last successful output', () => {
	const text = renderPreview({
		state: {
			kind: 'result',
			result: { outcome: 'error', error: { code: 'JLT100', message: 'Outer.', innerErrors: [{ message: 'Inner\nline two.' }] } }
		},
		lastOutput: '{}'
	});

	assert.equal(text, [
		'// Error: Outer. (JLT100)',
		'//   Caused by: Inner',
		'// line two.',
		'// Showing the output from the last successful run.',
		'{}',
		''
	].join('\n'));
});

test('a skipped run counts the transformer\'s errors', () => {
	const one = renderPreview({ state: { kind: 'result', result: { outcome: 'skipped', transformerErrorCount: 1 } } });
	const two = renderPreview({ state: { kind: 'result', result: { outcome: 'skipped', transformerErrorCount: 2 } } });

	assert.match(one, /has 1 error\./);
	assert.match(two, /has 2 errors\./);
});

test('a successful run without output shows null', () => {
	assert.equal(renderPreview({ state: { kind: 'result', result: { outcome: 'success' } } }).split('\n').at(-2), 'null');
});

test('without an input file or a running server, the preview says why', () => {
	assert.match(renderPreview({ state: { kind: 'noInput' } }), /Choose Preview Input/);
	assert.match(renderPreview({ state: { kind: 'validationDisabled' } }), /jolt\.validation\.enabled/);
	assert.match(renderPreview({ state: { kind: 'serverFailed', message: 'No .NET.' } }), /isn't running: No \.NET\./);
});

test('an input file\'s expected output is kept beside it', () => {
	assert.equal(getExpectedFileName('multi-item-order.input.json'), 'multi-item-order.expected.json');
	assert.equal(getExpectedFileName('methods.json'), undefined);
	// An input file written as JSONC has its expected output written as JSONC too.
	assert.equal(getExpectedFileName('multi-item-order.input.jsonc'), 'multi-item-order.expected.jsonc');
	assert.ok(isExpectedFileName('multi-item-order.expected.json'));
	assert.ok(isExpectedFileName('multi-item-order.Expected.JSONC'));
	assert.ok(!isExpectedFileName('multi-item-order.input.jsonc'));
});

test('input files may be written as JSON or JSONC', () => {
	assert.equal(getInputName('multi-item-order.input.jsonc'), 'multi-item-order');
	assert.equal(getInputName('.input.jsonc'), undefined);
});

test('new files are given the JSONC endings when created as JSONC', () => {
	assert.deepEqual(getNewFileSuffixes(false), { transformer: '.jolt.json', input: '.input.json' });
	assert.deepEqual(getNewFileSuffixes(true), { transformer: '.jolt.jsonc', input: '.input.jsonc' });
});

test('the output is compared with the expected one as JSON', () => {
	assert.equal(compareWithExpected('{ "a": 1, "b": [true, null] }', '{\n  "b": [true, null],\n  "a": 1.0\n}'), 'matches');
	assert.equal(compareWithExpected('{ "a": 1 }', '{ "a": 2 }'), 'differs');
	assert.equal(compareWithExpected('{ "a": 1 }', '{ "a": 1, "b": 2 }'), 'differs');
	assert.equal(compareWithExpected('[1, 2]', '[2, 1]'), 'differs');
	assert.equal(compareWithExpected('{ "a": [] }', '{ "a": {} }'), 'differs');
	assert.equal(compareWithExpected('"1"', '1'), 'differs');
	assert.equal(compareWithExpected('null', 'null'), 'matches');
	assert.equal(compareWithExpected('{ "a": ', '{}'), 'invalid');
	assert.equal(compareWithExpected('', '{}'), 'invalid');
});

test('the preview\'s lenses save, compare with, or open the expected output', () => {
	const actions = (hasOutput: boolean, hasExpected: boolean, comparison?: 'matches' | 'differs' | 'invalid') =>
		getPreviewLenses('only', 1, { hasOutput, hasExpected, comparison }).slice(2).map(x => x.action);

	assert.deepEqual(actions(true, false), ['saveExpected']);
	assert.deepEqual(actions(false, false), []);
	assert.deepEqual(actions(true, true, 'matches'), ['openExpected']);
	assert.deepEqual(actions(true, true, 'differs'), ['compareExpected', 'saveExpected']);
	assert.deepEqual(actions(true, true, 'invalid'), ['openExpected']);
	// Without a successful run, there's nothing to compare, but the expected output can still be opened.
	assert.deepEqual(actions(false, true), ['openExpected']);
	assert.match(getPreviewLenses('only', 1, { hasOutput: true, hasExpected: true, comparison: 'differs' })[2].title, /Differs from Expected/);
});

test('the preview says how a successful run\'s output compares with the expected one', () => {
	const render = (comparison: 'matches' | 'differs' | 'invalid', outcome: 'success' | 'error' = 'success') => renderPreview({
		state: { kind: 'result', result: { outcome, output: '{}', error: { message: 'Boom' } } },
		expected: { comparison, path: '.jolt/a/x.expected.json' }
	});

	assert.match(render('matches'), /\/\/ Matches the expected output in \.jolt\/a\/x\.expected\.json\./);
	assert.match(render('differs'), /\/\/ Differs from the expected output/);
	assert.match(render('invalid'), /isn't valid JSON/);
	assert.doesNotMatch(render('matches', 'error'), /expected output/);
});

test('called custom methods are named by their qualified names, as each call resolves', () => {
	const text = JSON.stringify({ a: '#acme.shout($.a)', b: '#shout($.b)', c: '#trim($.c)', d: '#acme.trim($.d)', e: '#lookupRegion($.e)', f: '#unknown()' });

	assert.deepEqual(getCalledCustomMethods(text, ['acme.shout', 'acme.trim', 'lookupRegion']), ['acme.shout', 'acme.trim', 'lookupRegion']);
	assert.deepEqual(getCalledMethodNames(text), ['acme.shout', 'shout', 'trim', 'acme.trim', 'lookupRegion', 'unknown']);
});
