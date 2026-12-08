import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { addToExistingMethodsFile, createMethodsFileText, findUnlistedNames } from '../language/methodsFileTemplate';

const library = new Set(['valueOf', 'toUpperCase', 'foreach', 'transformWith']);
const transformer = (value: unknown) => JSON.stringify(value);

test('finds the custom methods that transformers call, with parameters from a call', () => {
	const names = findUnlistedNames([
		{ text: transformer({ a: '#lookupRegion($.country)', b: '#tagsFor($.items, @x: @x.id)', c: '#valueOf($.c)->#toUpperCase()' }) },
		{ text: transformer({ '#foreach(@x in $.items) into \'out\'': [{ d: '#lookupRegion(@x.country)' }] }) }
	], library);

	assert.deepEqual(names.methods, [
		{ name: 'lookupRegion', description: '', parameters: [{ name: 'arg1', kind: 'value' }] },
		{ name: 'tagsFor', description: '', parameters: [{ name: 'arg1', kind: 'value' }, { name: 'arg2', kind: 'lambda', lambdaVariables: ['x'] }] }
	]);
	assert.deepEqual(names.transformers, []);
});

test('a piped call\'s parameters start with the value piped into it, unless a call that isn\'t piped is found', () => {
	const piped = findUnlistedNames([{ text: transformer({ a: '@x->#pad(2)', b: '@y->format()' }) }], library);

	assert.deepEqual(piped.methods.map(x => [x.name, x.parameters.length]), [['format', 1], ['pad', 2]]);

	const both = findUnlistedNames([{ text: transformer({ a: '@x->#pad(2)', b: '#pad(@y, 3, \'0\')' }) }], library);

	assert.equal(both.methods[0].parameters.length, 3);
});

test('leaves out names that are listed already, and names within string literals', () => {
	const names = findUnlistedNames([{
		text: transformer({ a: '#known(1)', b: '#valueOf(\'#notACall(1)\')', c: '#transformWith($.c, \'address\')', d: '#transformWith($.d, \'listed\')' }),
		listedMethods: new Set(['known']),
		listedTransformers: new Set(['listed'])
	}], library);

	assert.deepEqual(names.methods, []);
	assert.deepEqual(names.transformers, ['address']);
});

test('a new methods file lists the names, with the cursor on the first description to fill in', () => {
	const created = createMethodsFileText({ methods: [{ name: 'lookupRegion', description: '', parameters: [] }], transformers: ['address'] });
	const file = JSON.parse(created.text);

	assert.deepEqual(file.transformers, ['address']);
	assert.equal(file.methods[0].name, 'lookupRegion');
	assert.equal(created.text.slice(created.cursorOffset - '"description": "'.length, created.cursorOffset + 1), '"description": ""');

	// Without transformers, the property is left out, as an empty list would report every #transformWith call.
	const empty = createMethodsFileText({ methods: [], transformers: [] }, '\r\n');

	assert.deepEqual(JSON.parse(empty.text), { methods: [] });
	assert.ok(empty.text.includes('\r\n'));
	assert.equal(empty.text[empty.cursorOffset - 1], '[');
});

test('the names are added to an existing methods file, keeping its formatting', () => {
	const existing = '{\n  "methods": [\n    { "name": "known", "description": "Known." }\n  ]\n}\n';
	const updated = addToExistingMethodsFile(existing, { methods: [{ name: 'added', description: '', parameters: [] }], transformers: ['address'] })!;
	const file = JSON.parse(updated);

	assert.deepEqual(file.methods.map((x: { name: string }) => x.name), ['known', 'added']);
	assert.deepEqual(file.transformers, ['address']);
	assert.match(updated, /\n {6}"name": "added"/);
	assert.equal(addToExistingMethodsFile('{ "methods": [', { methods: [], transformers: [] }), undefined);

	// Names that the file has already aren't added again.
	assert.equal(addToExistingMethodsFile(updated, { methods: [{ name: 'known', description: '', parameters: [] }], transformers: ['address'] }), updated);
});

test('a qualified call is a method in a namespace, and listed methods are called by either name', () => {
	const names = findUnlistedNames([
		{ text: transformer({ a: '#acme.text.shout($.a)', b: '#valueOf($.b)->#acme.trim()', c: '#region($.c)', d: '#acme.region($.d)' }), listedMethods: new Set(['region', 'acme.region']) }
	], library);

	assert.deepEqual(names.methods, [
		{ name: 'shout', namespace: 'acme.text', description: '', parameters: [{ name: 'arg1', kind: 'value' }] },
		{ name: 'trim', namespace: 'acme', description: '', parameters: [{ name: 'arg1', kind: 'value' }] }
	]);
});

test('a method is added to an existing methods file unless it has the same name in the same namespace', () => {
	const existing = JSON.stringify({ methods: [{ name: 'shout', namespace: 'acme' }] }, undefined, 2);
	const result = addToExistingMethodsFile(existing, {
		methods: [{ name: 'shout', namespace: 'acme', description: '', parameters: [] }, { name: 'shout', description: '', parameters: [] }],
		transformers: []
	});

	assert.deepEqual(JSON.parse(result!).methods, [{ name: 'shout', namespace: 'acme' }, { name: 'shout', description: '', parameters: [] }]);
});
