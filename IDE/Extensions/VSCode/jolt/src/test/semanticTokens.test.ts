import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { LibraryMethod, libraryMethods } from '../language/library';
import { getSemanticTokens } from '../language/semanticTokens';

const customMethod: LibraryMethod = {
	name: 'lookupRegion',
	validOn: ['propertyValue'],
	isValueGenerator: false,
	isUnsafe: false,
	parameters: [],
	source: '.jolt/methods.json'
};

/** The tokens of a transformer as "text: type[.modifier...]", which is easier to read in a failure than offsets. */
function tokensOf(text: string, methods: readonly LibraryMethod[] = libraryMethods): string[] {
	return getSemanticTokens(text, methods).map(x => `${text.slice(x.start, x.end)}: ${[x.type, ...x.modifiers].join('.')}`);
}

test('library methods are default library functions, including the "#"', () => {
	assert.deepEqual(tokensOf('{ "a": "#valueOf($.a)" }'), ['#valueOf: function.defaultLibrary']);
});

test('piped methods are found with or without their "#"', () => {
	assert.deepEqual(tokensOf('{ "a": "#valueOf($.a)->#trim()?->toUpperCase()" }'), [
		'#valueOf: function.defaultLibrary',
		'#trim: function.defaultLibrary',
		'toUpperCase: function.defaultLibrary'
	]);
});

test('unsafe library methods have the unsafe modifier', () => {
	assert.deepEqual(tokensOf('{ "a": "#eval(\'1\')" }'), ['#eval: function.defaultLibrary.unsafe']);
});

test('control statements are keywords', () => {
	assert.deepEqual(tokensOf('{ "#foreach(@x in $.a) into \'r\'": [] }').filter(x => x.startsWith('#')), ['#foreach: keyword']);
	assert.deepEqual(tokensOf('{ "a": "#if(true, 1, 2)" }'), ['#if: keyword']);
});

test('statement block methods are default library functions, as the grammar colors them', () => {
	assert.deepEqual(tokensOf('{ "a": "#setAt($.a, 1)" }'), ['#setAt: function.defaultLibrary']);
});

test('custom methods are plain functions', () => {
	assert.deepEqual(tokensOf('{ "a": "#lookupRegion($.a)" }', [...libraryMethods, customMethod]), ['#lookupRegion: function']);
});

test('methods that are not available are left to the grammar', () => {
	assert.deepEqual(tokensOf('{ "a": "#lookupRegion($.a)" }'), []);
});

test('a standard library method takes precedence over a custom method of the same name', () => {
	const shadowing = { ...customMethod, name: 'valueOf' };

	assert.deepEqual(tokensOf('{ "a": "#valueOf($.a)" }', [...libraryMethods, shadowing]), ['#valueOf: function.defaultLibrary']);
});

test('method names within string literals are not tokens', () => {
	assert.deepEqual(tokensOf(`{ "a": "#contains($.tags, '#valueOf ->trim @x')" }`), ['#contains: function.defaultLibrary']);
});

test('declared variables are variables, with the declaration marked', () => {
	assert.deepEqual(tokensOf('{ "@total": "1", "b": "@total" }'), ['@total: variable.declaration', '@total: variable']);
});

test('a variable declared with "into" is a variable', () => {
	assert.deepEqual(
		tokensOf('{ "#valueOf($.a) into @v": "", "b": "@v" }').filter(x => x.startsWith('@')),
		['@v: variable.declaration', '@v: variable']);
});

test('loop items, aliases, and pattern captures are parameters', () => {
	assert.deepEqual(
		tokensOf('{ "#foreach(@x;@i in $.a) into \'r\'": [ { "v": "@x", "n": "@i" } ] }').filter(x => x.startsWith('@')),
		['@x: parameter.declaration', '@i: parameter.declaration', '@x: parameter', '@i: parameter']);
	assert.deepEqual(
		tokensOf('{ "#using($.a as @u) into \'r\'": [ "#setAt(\'b\', @u)" ] }').filter(x => x.startsWith('@')),
		['@u: parameter.declaration', '@u: parameter']);
});

test('lambda parameters are parameters', () => {
	assert.deepEqual(
		tokensOf('{ "a": "#select($.a, @y: @y)" }').filter(x => x.startsWith('@')),
		['@y: parameter.declaration', '@y: parameter']);
});

test('a lambda parameter shadowing a variable is a parameter, and the variable is still a variable', () => {
	assert.deepEqual(
		tokensOf('{ "@y": "1", "a": "#select($.a, @y: @y) + @y" }').filter(x => x.startsWith('@')),
		['@y: variable.declaration', '@y: parameter.declaration', '@y: parameter', '@y: variable']);
});

test('@params is a default library variable', () => {
	assert.deepEqual(tokensOf('{ "a": "@params.name" }'), ['@params: variable.defaultLibrary']);
});

test('undeclared variables are left to the grammar', () => {
	assert.deepEqual(tokensOf('{ "a": "@missing", "@later": "1" }'), ['@later: variable.declaration']);
});

test('tokens are in document order', () => {
	const text = '{ "@n": "1", "a": "#select($.a, @y: @y->#toString())" }';
	const starts = getSemanticTokens(text, libraryMethods).map(x => x.start);

	assert.deepEqual(starts, [...starts].sort((a, b) => a - b));
	assert.equal(starts.length, 5);
});

test('transformers within a test file are tokenized', () => {
	const text = '{ "testGroups": [ { "tests": [ { "transformer": { "@a": "#valueOf($.b)", "c": "@a" } } ] } ] }';

	assert.deepEqual(tokensOf(text), ['@a: variable.declaration', '#valueOf: function.defaultLibrary', '@a: variable']);
});

test('an unterminated string is still tokenized', () => {
	assert.deepEqual(tokensOf('{ "a": "#valueOf($.a'), ['#valueOf: function.defaultLibrary']);
});

test('a document without strings has no tokens', () => {
	assert.deepEqual(tokensOf('{ "a": 1 }'), []);
	assert.deepEqual(tokensOf(''), []);
});

test('methods are colored as the name resolves, qualified or not', () => {
	const acmeTrim: LibraryMethod = { ...customMethod, name: 'trim', namespace: 'acme' };
	const acmeShout: LibraryMethod = { ...customMethod, name: 'shout', namespace: 'acme' };

	assert.deepEqual(tokensOf('{ "a": "#trim($.a) + #acme.trim($.a) + #shout($.a) + #zeta.shout($.a)" }', [...libraryMethods, acmeTrim, acmeShout]), [
		'#trim: function.defaultLibrary',
		'#acme.trim: function',
		'#shout: function'
	]);
});
