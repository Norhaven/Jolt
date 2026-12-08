import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { getShadowedNamespacedMethods, LibraryMethod, libraryMethods, resolveMethod } from '../language/library';
import { getQualificationFixes } from '../language/qualifiedNames';

function custom(name: string, namespace?: string): LibraryMethod {
	return { name, ...(namespace ? { namespace } : {}), validOn: ['propertyValue'], isValueGenerator: false, isUnsafe: false, parameters: [], source: '.jolt/methods.json' };
}

const acmeTrim = custom('trim', 'acme');
const acmeShout = custom('shout', 'acme');
const zetaShout = custom('shout', 'zeta');
const acmeRegion = custom('region', 'acme');
const unscopedRegion = custom('region');

function describe(method: LibraryMethod | undefined): string | undefined {
	return method && (method.source === undefined ? `library:${method.name}` : `${method.namespace ?? ''}:${method.name}`);
}

/** Applies a fix's replacements to the text, last first so that earlier offsets stay correct. */
function apply(text: string, replacements: { start: number; end: number; text: string }[]): string {
	return [...replacements].sort((a, b) => b.start - a.start).reduce((x, r) => x.slice(0, r.start) + r.text + x.slice(r.end), text);
}

function fixesAt(text: string, marker: string, methods: readonly LibraryMethod[]) {
	return getQualificationFixes(text, text.indexOf(marker) + 1, methods).map(x => ({ title: x.title, result: apply(text, x.replacements), changesMethod: x.changesMethod }));
}

test('a name alone resolves to the standard library, then a method outside of any namespace, then one namespace', () => {
	const methods = [...libraryMethods, acmeTrim, acmeShout, acmeRegion, unscopedRegion];

	assert.equal(describe(resolveMethod(methods, 'trim')), 'library:trim');
	assert.equal(describe(resolveMethod(methods, 'acme.trim')), 'acme:trim');
	assert.equal(describe(resolveMethod(methods, 'region')), ':region');
	assert.equal(describe(resolveMethod(methods, 'acme.region')), 'acme:region');
	assert.equal(describe(resolveMethod(methods, 'shout')), 'acme:shout');
	assert.equal(resolveMethod(methods, 'zeta.shout'), undefined);
	assert.equal(resolveMethod([...methods, zetaShout], 'shout'), undefined);
	assert.equal(describe(resolveMethod([...methods, zetaShout], 'zeta.shout')), 'zeta:shout');
});

test('the namespaced methods that a name alone doesn\'t call are shadowed', () => {
	const methods = [...libraryMethods, acmeTrim, acmeShout, zetaShout];

	assert.deepEqual(getShadowedNamespacedMethods(methods, 'trim').map(describe), ['acme:trim']);
	assert.deepEqual(getShadowedNamespacedMethods(methods, 'shout').map(describe), ['acme:shout', 'zeta:shout']);
	assert.deepEqual(getShadowedNamespacedMethods([...libraryMethods, acmeShout], 'shout'), []);
});

test('a call by name alone to a method in a namespace can be qualified, in one call or all of them', () => {
	const text = '{ "a": "#shout($.a)", "b": "#valueOf($.b)->#shout()", "c": "#acme.shout($.c)" }';

	assert.deepEqual(fixesAt(text, '#shout($.a)', [...libraryMethods, acmeShout]), [
		{ title: 'Qualify with its namespace: call as \'#acme.shout\'', result: '{ "a": "#acme.shout($.a)", "b": "#valueOf($.b)->#shout()", "c": "#acme.shout($.c)" }', changesMethod: false },
		{ title: 'Qualify with its namespace: call as \'#acme.shout\' in all 2 calls in this file', result: '{ "a": "#acme.shout($.a)", "b": "#valueOf($.b)->#acme.shout()", "c": "#acme.shout($.c)" }', changesMethod: false }
	]);
});

test('a qualified call can have its namespace removed when the name alone calls the same method', () => {
	const text = '{ "a": "#acme.shout($.a)", "b": "#acme.trim($.b)" }';
	const methods = [...libraryMethods, acmeShout, acmeTrim];

	assert.deepEqual(fixesAt(text, '#acme.shout', methods), [
		{ title: 'Remove the namespace: call as \'#shout\'', result: '{ "a": "#shout($.a)", "b": "#acme.trim($.b)" }', changesMethod: false }
	]);

	// The name alone calls the standard library's #trim, so the namespace can't be removed.
	assert.deepEqual(fixesAt(text, '#acme.trim', methods), []);
});

test('a call by name alone to another method can call the method in a namespace instead', () => {
	const text = '{ "a": "#trim($.a)", "b": "#region($.b)" }';
	const methods = [...libraryMethods, acmeTrim, acmeRegion, unscopedRegion];

	assert.deepEqual(fixesAt(text, '#trim', methods), [
		{ title: 'Call \'#acme.trim\' instead of the standard library method', result: '{ "a": "#acme.trim($.a)", "b": "#region($.b)" }', changesMethod: true }
	]);
	assert.deepEqual(fixesAt(text, '#region', methods), [
		{ title: 'Call \'#acme.region\' instead of the method outside of any namespace', result: '{ "a": "#trim($.a)", "b": "#acme.region($.b)" }', changesMethod: true }
	]);
});

test('a call by a name in several namespaces can call either of them', () => {
	const text = '{ "a": "#shout($.a)" }';

	assert.deepEqual(fixesAt(text, '#shout', [...libraryMethods, acmeShout, zetaShout]).map(x => x.result), [
		'{ "a": "#acme.shout($.a)" }',
		'{ "a": "#zeta.shout($.a)" }'
	]);
});

test('nothing is offered outside of a method call, or for methods that are in no namespace', () => {
	const text = '{ "a": "#valueOf($.a)", "b": "#region($.b)" }';

	assert.deepEqual(fixesAt(text, '$.a', [...libraryMethods, acmeShout]), []);
	assert.deepEqual(fixesAt(text, '#valueOf', [...libraryMethods, acmeShout]), []);
	assert.deepEqual(fixesAt(text, '#region', [...libraryMethods, unscopedRegion]), []);
});
