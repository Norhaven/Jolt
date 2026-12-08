import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { getCallContext } from '../language/signatureHelp';

test('no call context outside of a call', () => {
	assert.equal(getCallContext('$.a.b'), undefined);
	assert.equal(getCallContext('#valueOf($.a)'), undefined);
	assert.equal(getCallContext('#valueOf'), undefined);
});

test('the first argument is active after the opening parenthesis', () => {
	assert.deepEqual(getCallContext('#valueOf('), { name: 'valueOf', isPiped: false, argumentIndex: 0 });
});

test('commas advance the active argument', () => {
	assert.deepEqual(getCallContext('#substring($.a, 1, '), { name: 'substring', isPiped: false, argumentIndex: 2 });
});

test('a piped call is recognized', () => {
	assert.deepEqual(getCallContext('$.a->#take(3, '), { name: 'take', isPiped: true, argumentIndex: 1 });
	assert.deepEqual(getCallContext('$.a -> #take('), { name: 'take', isPiped: true, argumentIndex: 0 });
	assert.deepEqual(getCallContext('@x.items?->#take('), { name: 'take', isPiped: true, argumentIndex: 0 });
});

test('the innermost unclosed call is used', () => {
	assert.deepEqual(getCallContext('#outer($.a, #inner('), { name: 'inner', isPiped: false, argumentIndex: 0 });
	assert.deepEqual(getCallContext('#outer(#inner($.a, $.b), '), { name: 'outer', isPiped: false, argumentIndex: 1 });
});

test('commas within literals and nested brackets do not separate arguments', () => {
	assert.equal(getCallContext(`#join('a, b', `)?.argumentIndex, 1);
	// Two quotes are a quote within the literal, and a backslash (\\ in the JSON) is text that doesn't escape one.
	assert.equal(getCallContext(`#join('it''s, here', `)?.argumentIndex, 1);
	assert.equal(getCallContext(`#join('ends with \\\\', 'a, b', `)?.argumentIndex, 2);
	assert.equal(getCallContext('#f([1, 2, 3], ')?.argumentIndex, 1);
	assert.equal(getCallContext(`#f({ 'a': 1, 'b': 2 }, `)?.argumentIndex, 1);
	assert.equal(getCallContext('#f((1, 2), ')?.argumentIndex, 1);
});

test('commas and parentheses within regex literals do not separate arguments', () => {
	assert.equal(getCallContext('#regexReplace($.a, /(a{1,2})/, ')?.argumentIndex, 2);
	assert.equal(getCallContext('#regexReplace($.a, /[/,)]/i, ')?.argumentIndex, 2);
	assert.equal(getCallContext('#regexReplace($.a, /[]),]/, ')?.argumentIndex, 2, 'because a ] straight after the [ is part of the class');
	// A slash with a backslash before it (\\ in the JSON) is part of the pattern.
	assert.equal(getCallContext(`#regexReplace($.a, /a\\\\/,/, `)?.argumentIndex, 2);
	assert.deepEqual(getCallContext('#isRegexMatch($.a, /a,b'), { name: 'isRegexMatch', isPiped: false, argumentIndex: 1 }, 'because the regex literal is still being written');
});

test('regex literals after a [ or : within a pattern are skipped', () => {
	assert.equal(getCallContext('#f([/a)/], ')?.argumentIndex, 1, 'because the ) is part of the regex literal after the [');
	assert.equal(getCallContext("#f({ 'a': /(,]/ }, ")?.argumentIndex, 1, 'because the regex literal after the : is skipped');
	assert.equal(getCallContext('#f([_, /a/ in ..], ')?.argumentIndex, 1);
});

test('a slash after a value is a division rather than a regex literal', () => {
	assert.equal(getCallContext('#roundTo($.a / 2, ')?.argumentIndex, 1);
	assert.equal(getCallContext('#roundTo((@x) / 2, ')?.argumentIndex, 1);
});

test('the call is found from within a nested bracket in its arguments', () => {
	assert.deepEqual(getCallContext('#f($.a, [1, '), { name: 'f', isPiped: false, argumentIndex: 1 });
});

test('a lambda argument does not hide the call', () => {
	assert.deepEqual(getCallContext('#orderBy($.items, @x: @x.'), { name: 'orderBy', isPiped: false, argumentIndex: 1 });
});

test('a qualified method name is the call\'s name', () => {
	assert.deepEqual(getCallContext('#acme.shout($.a, '), { name: 'acme.shout', isPiped: false, argumentIndex: 1 });
	assert.deepEqual(getCallContext('#valueOf($.a)->#acme.text.shout('), { name: 'acme.text.shout', isPiped: true, argumentIndex: 0 });
});
