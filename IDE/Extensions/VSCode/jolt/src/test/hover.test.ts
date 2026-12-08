import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { getMethodReferenceAt } from '../language/hover';

const text = `{ "result": "#valueOf($.a)->#toUpperCase()" }`;

test('finds the method under the cursor', () => {
	const start = text.indexOf('#valueOf');

	assert.deepEqual(getMethodReferenceAt(text, text.indexOf('valueOf') + 2), { name: 'valueOf', start, end: start + '#valueOf'.length });
});

test('finds a piped method', () => {
	assert.equal(getMethodReferenceAt(text, text.indexOf('toUpperCase'))?.name, 'toUpperCase');
});

test('the hash and the end of the name are part of the reference', () => {
	assert.equal(getMethodReferenceAt(text, text.indexOf('#valueOf'))?.name, 'valueOf');
	assert.equal(getMethodReferenceAt(text, text.indexOf('('))?.name, 'valueOf');
});

test('no reference outside of a method name', () => {
	assert.equal(getMethodReferenceAt(text, text.indexOf('$.a') + 1), undefined);
	assert.equal(getMethodReferenceAt(text, 4), undefined);
});

test('no reference outside of a JSON string', () => {
	const outside = '{ "a": "#valueOf($.a)", "b": 1 }';

	assert.equal(getMethodReferenceAt(outside, outside.indexOf('1')), undefined);
});

test('a method name within a string literal is not a reference', () => {
	const literal = `{ "a": "#contains($.tags, '#count') && #count($.b) > 1" }`;

	assert.equal(getMethodReferenceAt(literal, literal.indexOf('count')), undefined);
	assert.equal(getMethodReferenceAt(literal, literal.lastIndexOf('count'))?.name, 'count');
});

test('a doubled quote within a string literal does not end it', () => {
	const literal = `{ "a": "#concat('it''s #count', $.b)" }`;

	assert.equal(getMethodReferenceAt(literal, literal.indexOf('count')), undefined);
});

test('finds a piped method written without its "#"', () => {
	const piped = `{ "a": "#valueOf($.a)?->toUpperCase()" }`;
	const start = piped.indexOf('toUpperCase');

	assert.deepEqual(getMethodReferenceAt(piped, start + 2), { name: 'toUpperCase', start, end: start + 'toUpperCase'.length });
});

test('a qualified name is the whole reference, piped or not', () => {
	const qualified = `{ "result": "#acme.text.shout($.a)->acme.shout()" }`;
	const start = qualified.indexOf('#acme.text.shout');

	assert.deepEqual(getMethodReferenceAt(qualified, qualified.indexOf('text')), { name: 'acme.text.shout', start, end: start + '#acme.text.shout'.length });
	assert.equal(getMethodReferenceAt(qualified, qualified.lastIndexOf('shout'))?.name, 'acme.shout');
});
