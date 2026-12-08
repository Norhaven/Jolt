import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { CustomMethodsResolver, MethodsFile, parseMethodsFile } from '../language/customMethods';

const builtIns = new Set(['valueOf', 'select']);

function parse(json: unknown) {
	return parseMethodsFile(typeof json === 'string' ? json : JSON.stringify(json, null, 2), 'methods.json', builtIns);
}

function methodsFile(root: boolean | undefined, ...names: string[]) {
	return JSON.stringify({ root, methods: names.map(name => ({ name, description: `${name} described` })) });
}

function createResolver(files: Record<string, string>) {
	const reads: string[] = [];
	const notified: [string, MethodsFile | undefined][] = [];
	const resolver = new CustomMethodsResolver(
		{ readFile: async path => { reads.push(path); return files[path]; } },
		builtIns,
		path => `label:${path}`,
		(path, file) => notified.push([path, file]));

	return { resolver, reads, notified };
}

test('transformers are read, with invalid entries reported and duplicates removed', () => {
	const file = parse({ transformers: ['address', '', 42, 'person', 'address'] });

	assert.deepEqual(file.transformers, ['address', 'person']);
	assert.equal(file.problems.length, 2);
	assert.deepEqual(parse({ transformers: [] }).transformers, []);
	assert.equal(parse({}).transformers, undefined);
	assert.equal(parse({ transformers: 'address' }).transformers, undefined);
	assert.equal(parse({ transformers: 'address' }).problems.length, 1);
});

test('a transformer may be listed with the path of its file', () => {
	const file = parseMethodsFile(
		JSON.stringify({ transformers: ['address', { name: 'person', path: 'people/person.jolt.json' }, { name: 'nameless' }, { path: 'x.jolt.json' }, { name: 'bad', path: 5 }] }, null, 2),
		'methods.json',
		builtIns,
		'/p/.jolt/methods.json');

	assert.deepEqual(file.transformers, ['address', 'person', 'nameless', 'bad']);
	assert.deepEqual(file.transformerEntries.map(x => [x.name, x.file]), [['address', undefined], ['person', 'people/person.jolt.json'], ['nameless', undefined], ['bad', undefined]]);
	// The entry without a name, and the path that isn't a string, are reported.
	assert.equal(file.problems.length, 2);

	const person = file.transformerEntries[1].definition!;

	assert.equal(person.path, '/p/.jolt/methods.json');
	assert.equal(person.end.character - person.start.character, '"person"'.length);
});

test('the closest methods file\'s entry for a transformer is used', async () => {
	const { resolver } = createResolver({
		'/p/a/.jolt/methods.json': JSON.stringify({ transformers: [{ name: 'address', path: 'near.jolt.json' }] }),
		'/p/.jolt/methods.json': JSON.stringify({ transformers: [{ name: 'address', path: 'far.jolt.json' }, 'person'] })
	});
	const entries = await resolver.getTransformerEntries(['/p/a/.jolt/methods.json', '/p/.jolt/methods.json']);

	assert.deepEqual(entries.map(x => [x.name, x.file, x.methodsFile]), [
		['address', 'near.jolt.json', '/p/a/.jolt/methods.json'],
		['person', undefined, '/p/.jolt/methods.json']
	]);
});

test('the context is unknown when no methods file applies or lists transformers', async () => {
	const { resolver } = createResolver({ '/p/.jolt/methods.json': JSON.stringify({ methods: [{ name: 'custom' }] }) });

	assert.deepEqual(await resolver.getContext(['/q/.jolt/methods.json']), { methods: undefined, transformers: undefined });

	const context = await resolver.getContext(['/p/.jolt/methods.json']);

	assert.deepEqual(context.methods?.map(x => x.name), ['custom']);
	assert.equal(context.transformers, undefined);
});

test('the context merges methods and transformers up to the root file', async () => {
	const { resolver } = createResolver({
		'/p/a/.jolt/methods.json': JSON.stringify({ methods: [{ name: 'local' }], transformers: ['address'] }),
		'/p/.jolt/methods.json': JSON.stringify({ root: true, methods: [{ name: 'global' }], transformers: ['person', 'address'] }),
		'/.jolt/methods.json': JSON.stringify({ transformers: ['ignored'] })
	});

	const context = await resolver.getContext(['/p/a/.jolt/methods.json', '/p/.jolt/methods.json', '/.jolt/methods.json']);

	assert.deepEqual(context.methods?.map(x => x.name), ['local', 'global']);
	assert.deepEqual(context.transformers, ['address', 'person']);
});

test('a valid file produces property value methods with their parameters', () => {
	const file = parse({
		methods: [{
			name: 'ReverseString',
			description: 'Reverses a string',
			example: '#ReverseString($.a)',
			returnType: 'ReversedString',
			parameters: [{ name: 'value' }, { name: 'convert', kind: 'lambda' }]
		}]
	});

	assert.deepEqual(file.problems, []);
	assert.equal(file.isRoot, false);
	assert.deepEqual(file.methods, [{
		name: 'ReverseString',
		description: 'Reverses a string',
		example: '#ReverseString($.a)',
		validOn: ['propertyValue'],
		isValueGenerator: false,
		isUnsafe: false,
		returnType: 'ReversedString',
		parameters: [
			{ name: 'value', kind: 'value', isOptional: false, isVariadic: false, isLazy: false },
			{ name: 'convert', kind: 'lambda', isOptional: false, isVariadic: false, isLazy: false }
		],
		source: 'methods.json'
	}]);
});

test('methods record where their names are defined when the path is given', () => {
	const text = JSON.stringify({ methods: [{ name: 'first' }, { name: 'second' }] }, null, 2);
	const file = parseMethodsFile(text, 'methods.json', builtIns, 'file:///p/.jolt/methods.json');

	assert.deepEqual(file.methods.map(x => x.definition), [
		{ path: 'file:///p/.jolt/methods.json', start: { line: 3, character: 14 }, end: { line: 3, character: 21 } },
		{ path: 'file:///p/.jolt/methods.json', start: { line: 6, character: 14 }, end: { line: 6, character: 22 } }
	]);
});

test('the return type is optional and must be a non-empty string', () => {
	const file = parse({
		methods: [
			{ name: 'none' },
			{ name: 'blank', returnType: '  ' },
			{ name: 'notString', returnType: 42 }
		]
	});

	assert.deepEqual(file.methods.map(x => x.returnType), [undefined, undefined, undefined]);
	assert.equal(file.problems.length, 1);
	assert.match(file.problems[0].message, /"returnType" must be a string/);
});

test('lambda parameters may name the variables they bind', () => {
	const file = parse({
		methods: [{
			name: 'combine',
			parameters: [{ name: 'value' }, { name: 'combiner', kind: 'lambda', lambdaVariables: ['@left', 'right'] }]
		}]
	});

	assert.deepEqual(file.problems, []);
	assert.deepEqual(file.methods[0].parameters[1].lambdaVariables, ['left', 'right']);
	assert.equal(file.methods[0].parameters[0].lambdaVariables, undefined);
});

test('invalid lambda variables are ignored without skipping the method', () => {
	const lambda = (lambdaVariables: unknown, kind = 'lambda') => ({ name: 'f', kind, lambdaVariables });
	const file = parse({
		methods: [
			{ name: 'notLambda', parameters: [lambda(['x'], 'value')] },
			{ name: 'notArray', parameters: [lambda('x')] },
			{ name: 'empty', parameters: [lambda([])] },
			{ name: 'tooMany', parameters: [lambda(['a', 'b', 'c'])] },
			{ name: 'badName', parameters: [lambda(['1a'])] },
			{ name: 'repeated', parameters: [lambda(['a', '@a'])] }
		]
	});

	assert.equal(file.methods.length, 6);
	assert.ok(file.methods.every(x => x.parameters[0].lambdaVariables === undefined));
	assert.equal(file.problems.length, 6);
	assert.match(file.problems[0].message, /only applies to parameters whose "kind" is "lambda"/);
	assert.match(file.problems[5].message, /must not repeat/);
});

test('the root flag is read', () => {
	assert.equal(parse({ root: true, methods: [] }).isRoot, true);
});

test('invalid JSON is reported once and contributes no methods', () => {
	const file = parse('{ "methods": [ { "name": "a" } ');

	assert.equal(file.methods.length, 0);
	assert.equal(file.problems.length, 1);
	assert.equal(file.problems[0].severity, 'error');
});

test('invalid entries are skipped and reported at their location', () => {
	const file = parse({
		methods: [
			{ name: 'good' },
			{ name: '1bad' },
			{ description: 'no name' },
			'not an object',
			{ name: 'badKind', parameters: [{ name: 'x', kind: 'expression' }] },
			{ name: 'badParameter', parameters: [{}] }
		]
	});

	assert.deepEqual(file.methods.map(x => x.name), ['good']);
	assert.equal(file.problems.length, 5);
	assert.ok(file.problems.every(x => x.severity === 'warning'));
	assert.deepEqual(file.problems[0].start, { line: 6, character: 14 });
});

test('methods that share a name with a standard library method are ignored', () => {
	const file = parse({ methods: [{ name: 'valueOf' }, { name: 'custom' }] });

	assert.deepEqual(file.methods.map(x => x.name), ['custom']);
	assert.match(file.problems[0].message, /standard library method/);
});

test('later duplicates within the same file are ignored', () => {
	const file = parse({ methods: [{ name: 'a', description: 'first' }, { name: 'a', description: 'second' }] });

	assert.deepEqual(file.methods.map(x => x.description), ['first']);
	assert.equal(file.problems.length, 1);
});

test('files up the folder hierarchy are merged, with closer files taking precedence', async () => {
	const { resolver } = createResolver({
		'/p/a/.jolt/methods.json': methodsFile(undefined, 'shared', 'local'),
		'/p/.jolt/methods.json': methodsFile(undefined, 'shared', 'global')
	});

	const methods = await resolver.getMethods(['/p/a/b/.jolt/methods.json', '/p/a/.jolt/methods.json', '/p/.jolt/methods.json']);

	assert.deepEqual(methods.map(x => [x.name, x.source]), [
		['shared', 'label:/p/a/.jolt/methods.json'],
		['local', 'label:/p/a/.jolt/methods.json'],
		['global', 'label:/p/.jolt/methods.json']
	]);
});

test('a root file stops files further up from being merged', async () => {
	const { resolver } = createResolver({
		'/p/a/.jolt/methods.json': methodsFile(true, 'local'),
		'/p/.jolt/methods.json': methodsFile(undefined, 'global')
	});

	const methods = await resolver.getMethods(['/p/a/.jolt/methods.json', '/p/.jolt/methods.json']);

	assert.deepEqual(methods.map(x => x.name), ['local']);
});

test('the applicable paths are the existing files up to the root file, closest first', async () => {
	const { resolver } = createResolver({
		'/p/a/b/.jolt/methods.json': methodsFile(undefined, 'closest'),
		'/p/a/.jolt/methods.json': methodsFile(true, 'local'),
		'/.jolt/methods.json': methodsFile(undefined, 'global')
	});

	const paths = await resolver.getApplicablePaths(
		['/p/a/b/.jolt/methods.json', '/p/a/.jolt/methods.json', '/p/.jolt/methods.json', '/.jolt/methods.json']);

	assert.deepEqual(paths, ['/p/a/b/.jolt/methods.json', '/p/a/.jolt/methods.json']);
});

test('an invalid file is skipped without stopping files further up from being merged', async () => {
	const { resolver } = createResolver({
		'/p/a/.jolt/methods.json': '{ broken',
		'/p/.jolt/methods.json': methodsFile(undefined, 'global')
	});

	const methods = await resolver.getMethods(['/p/a/.jolt/methods.json', '/p/.jolt/methods.json']);

	assert.deepEqual(methods.map(x => x.name), ['global']);
});

test('files are read once, including files that do not exist', async () => {
	const { resolver, reads } = createResolver({ '/p/.jolt/methods.json': methodsFile(undefined, 'global') });
	const candidates = ['/p/a/.jolt/methods.json', '/p/.jolt/methods.json'];

	await resolver.getMethods(candidates);
	await resolver.getMethods(candidates);
	await Promise.all([resolver.getMethods(candidates), resolver.getMethods(candidates)]);

	assert.deepEqual(reads, candidates);
});

test('a refreshed file is read again and its changes are picked up', async () => {
	const files: Record<string, string> = { '/p/.jolt/methods.json': methodsFile(undefined, 'before') };
	const { resolver, notified } = createResolver(files);
	const candidates = ['/p/a/.jolt/methods.json', '/p/.jolt/methods.json'];

	await resolver.getMethods(candidates);

	files['/p/.jolt/methods.json'] = methodsFile(undefined, 'after');
	files['/p/a/.jolt/methods.json'] = methodsFile(undefined, 'created');
	await resolver.refresh('/p/.jolt/methods.json');
	resolver.invalidate('/p/a/.jolt/methods.json');

	assert.deepEqual((await resolver.getMethods(candidates)).map(x => x.name), ['created', 'after']);
	assert.deepEqual(notified.map(([path, file]) => [path, file !== undefined]), [
		['/p/a/.jolt/methods.json', false],
		['/p/.jolt/methods.json', true],
		['/p/.jolt/methods.json', true],
		['/p/a/.jolt/methods.json', true]
	]);
});

test('methods may be in a namespace, which may share a standard library method\'s name', () => {
	const file = parse({ methods: [{ name: 'valueOf', namespace: 'acme' }, { name: 'shout', namespace: 'acme.text' }, { name: 'shout' }] });

	assert.deepEqual(file.problems, []);
	assert.deepEqual(file.methods.map(x => [x.namespace, x.name]), [['acme', 'valueOf'], ['acme.text', 'shout'], [undefined, 'shout']]);
});

test('invalid namespaces and methods repeated within a namespace are ignored', () => {
	const file = parse({ methods: [{ name: 'a', namespace: 'acme-x' }, { name: 'b', namespace: 'acme.' }, { name: 'c', namespace: 1 }, { name: 'd', namespace: 'acme' }, { name: 'd', namespace: 'acme' }] });

	assert.deepEqual(file.methods.map(x => x.name), ['d']);
	assert.equal(file.problems.length, 4);
	assert.match(file.problems[0].message, /"namespace" must be/);
	assert.match(file.problems[3].message, /"acme\.d" is already defined/);
});

test('a closer methods file replaces a method with the same qualified name only', async () => {
	const { resolver } = createResolver({
		'a/.jolt/methods.json': JSON.stringify({ methods: [{ name: 'shout', namespace: 'acme', description: 'closer' }] }),
		'.jolt/methods.json': JSON.stringify({ methods: [{ name: 'shout', namespace: 'acme', description: 'further' }, { name: 'shout', description: 'unscoped' }] })
	});

	const methods = await resolver.getMethods(['a/.jolt/methods.json', '.jolt/methods.json']);

	assert.deepEqual(methods.map(x => x.description), ['closer', 'unscoped']);
});
