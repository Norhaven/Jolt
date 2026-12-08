import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { getMatchCaseSurroundings, getPropertyPosition, isInEmptyMatchCase, isInMatchCase, matchCaseSnippets, statementSnippets } from '../language/statementSnippets';

const cursor = '¦';

function positionAt(textWithCursor: string) {
	return getPropertyPosition(textWithCursor.replace(cursor, ''), textWithCursor.indexOf(cursor));
}

test('offered where a property name would go', () => {
	assert.deepEqual(positionAt('{ ¦ }'), { replaceLength: 0, replaceAfterLength: 0, labelPrefix: '', leadingCommaOffset: undefined, needsTrailingComma: false });
	assert.ok(positionAt('{\n  "a": 1,\n  ¦\n}'));
	assert.ok(positionAt('{ "a": { ¦ } }'));
	assert.ok(positionAt('[ { ¦ } ]'));
});

test('a partially typed label is replaced', () => {
	assert.equal(positionAt('{ #fore¦ }')?.replaceLength, 5);
	assert.equal(positionAt('{ "a": 1, @va¦ }')?.replaceLength, 3);
	assert.equal(positionAt('{ fore¦ }')?.replaceLength, 4);
});

test('a property name being typed is replaced, quotes included', () => {
	assert.deepEqual(positionAt('{ "#fore¦" }'), { replaceLength: 6, replaceAfterLength: 1, labelPrefix: '"', leadingCommaOffset: undefined, needsTrailingComma: false });
	assert.equal(positionAt('{ "#¦" }')?.replaceLength, 2);
	assert.equal(positionAt('{ "@na¦" }')?.replaceLength, 4);
});

test('a colon typed after the property name is replaced with it', () => {
	assert.equal(positionAt('{ "#fore¦": }')?.replaceAfterLength, 2);
	assert.equal(positionAt('{ "#fore¦" : }')?.replaceAfterLength, 3);
});

test('commas are added around a property name being typed', () => {
	const text = '{\n  "a": 1\n  "#fore¦"\n}';

	assert.equal(positionAt(text)?.leadingCommaOffset, text.indexOf('1') + 1);
	assert.equal(positionAt('{ "a": 1, "#fore¦" }')?.leadingCommaOffset, undefined);
	assert.equal(positionAt('{ "#fore¦" "b": 1 }')?.needsTrailingComma, true);
});

test('not offered within a property name that has a value, or more than a partial label', () => {
	assert.equal(positionAt('{ "#fore¦": 1 }'), undefined);
	assert.equal(positionAt('{ "#foreach(@x in $.a¦" }'), undefined);
	assert.equal(positionAt('{ "#fore¦ach" }'), undefined);
	assert.equal(positionAt('{ "plain¦" }'), undefined);
});

test('not offered within values, arrays, or outside of an object', () => {
	assert.equal(positionAt('{ "a": "#val¦" }'), undefined);
	assert.equal(positionAt('{ "a": ¦ }'), undefined);
	assert.equal(positionAt('{ "a": [ ¦ ] }'), undefined);
	assert.equal(positionAt('¦'), undefined);
});

test('a comma is added after the previous value when it has none', () => {
	const text = '{\n  "a": 1\n  ¦\n}';

	assert.equal(positionAt(text)?.leadingCommaOffset, text.indexOf('1') + 1);
	assert.equal(positionAt('{ "a": { "b": 2 } #fore¦ }')?.leadingCommaOffset, '{ "a": { "b": 2 }'.length);
	assert.equal(positionAt('{ "a": "x" ¦ }')?.leadingCommaOffset, '{ "a": "x"'.length);
});

test('a comma is added after the snippet when a property follows it', () => {
	assert.equal(positionAt('{ ¦ "a": 1 }')?.needsTrailingComma, true);
	assert.equal(positionAt('{\n  ¦\n  "a": 1\n}')?.needsTrailingComma, true);
	assert.equal(positionAt('{ "a": 1, ¦ }')?.needsTrailingComma, false);
});

test('each snippet inserts a single property', () => {
	for (const snippet of [...statementSnippets, ...matchCaseSnippets]) {
		const text = snippet.body
			.replace(/\$\{\d+:((?:[^}\\]|\\.)*)\}/g, '$1')
			.replace(/\\(.)/g, '$1');

		assert.equal(Object.keys(JSON.parse(`{ ${text} }`)).length, 1, snippet.label);
	}
});

function inMatchCase(textWithCursor: string) {
	return isInEmptyMatchCase(textWithCursor.replace(cursor, ''), textWithCursor.indexOf(cursor));
}

const match = `"#match($.a as @x) into 'r'"`;

test('match cases are offered in an empty object of a #match block', () => {
	assert.ok(inMatchCase(`{ ${match}: [ {¦} ] }`));
	assert.ok(inMatchCase(`{ ${match}: [\n\t{ "#is(1)": "a" },\n\t{ ¦ }\n] }`));
	assert.ok(inMatchCase(`{ "a": { "#match($.a) into 'r'": [ { ¦ } ] } }`));
});

test('match cases replace a property name being typed in a #match block', () => {
	assert.ok(inMatchCase(`{ ${match}: [ { "#i¦" } ] }`));
	assert.ok(inMatchCase(`{ ${match}: [ { #i¦ } ] }`));
});

test('match cases are not offered outside of an empty #match case', () => {
	assert.equal(inMatchCase(`{ ${match}: [ { "#is(1)": "a", ¦ } ] }`), false);
	assert.equal(inMatchCase(`{ ${match}: [ { "#is(1)": "¦" } ] }`), false);
	assert.equal(inMatchCase(`{ "#foreach(@x in $.a) into 'r'": [ { ¦ } ] }`), false);
	assert.equal(inMatchCase(`{ ${match}: { ¦ } }`), false);
	assert.equal(inMatchCase(`{ ${match}: [ { "#is(1)": { ¦ } } ] }`), false);
	assert.equal(inMatchCase('{ ¦ }'), false);
});

test('match case snippets have placeholders in their calls and a string value', () => {
	for (const snippet of matchCaseSnippets) {
		assert.match(snippet.body, /": "\$\{\d+:value\}"$/, snippet.label);
	}

	assert.equal(matchCaseSnippets.find(s => s.label === '#is && #given')!.body,
		'"#is(${1:pattern}) && #given(${2:condition})": "${3:value}"');
});

function inAnyMatchCase(textWithCursor: string) {
	return isInMatchCase(textWithCursor.replace(cursor, ''), textWithCursor.indexOf(cursor));
}

test('every property name location of a #match case is within it, so statement snippets are hidden there', () => {
	assert.ok(inAnyMatchCase(`{ ${match}: [ { ¦ } ] }`));
	assert.ok(inAnyMatchCase(`{ ${match}: [ { "#fo¦" } ] }`));
	assert.ok(inAnyMatchCase(`{ ${match}: [ { "#is(1)": "a", ¦ } ] }`));
	assert.ok(inAnyMatchCase(`{ ${match}: [ { "#is(1)": "a", "#fo¦" } ] }`));
	assert.ok(inAnyMatchCase(`{ ${match}: [ { "#is(1)": "a" ¦ } ] }`));
	assert.ok(inAnyMatchCase(`{ ${match}: [ { ¦ "#is(1)": "a" } ] }`));
});

test('objects within the value of a #match case, or elsewhere, are not within a case', () => {
	assert.equal(inAnyMatchCase(`{ ${match}: [ { "#is(1)": { ¦ } } ] }`), false);
	assert.equal(inAnyMatchCase(`{ "#foreach(@x in $.a) into 'r'": [ { ¦ } ] }`), false);
	assert.equal(inAnyMatchCase('{ ¦ }'), false);
});

function surroundingsAt(textWithCursor: string) {
	const text = textWithCursor.replace(cursor, '');
	const offset = textWithCursor.indexOf(cursor);
	const property = getPropertyPosition(text, offset)!;

	return getMatchCaseSurroundings(text, offset - property.replaceLength, offset + property.replaceAfterLength);
}

test('a match case is set apart from its braces by a space on either side, ending after its closing brace', () => {
	assert.deepEqual(surroundingsAt(`{ ${match}: [ {¦} ] }`), { before: ' ', after: ' }$0', extraReplaceLength: 1 });
	assert.deepEqual(surroundingsAt(`{ ${match}: [ {"#i¦"} ] }`), { before: ' ', after: ' }$0', extraReplaceLength: 1 });
	assert.deepEqual(surroundingsAt(`{ ${match}: [ {#i¦} ] }`), { before: ' ', after: ' }$0', extraReplaceLength: 1 });
});

test('the whitespace already beside a match case is kept, rather than another space', () => {
	assert.deepEqual(surroundingsAt(`{ ${match}: [ { ¦ } ] }`), { before: '', after: ' }$0', extraReplaceLength: 2 });
	assert.deepEqual(surroundingsAt(`{ ${match}: [ {¦\t } ] }`), { before: ' ', after: '\t }$0', extraReplaceLength: 3 });
});

test('a closing brace on a later line is left where it is, without a space before the line break', () => {
	assert.deepEqual(surroundingsAt(`{ ${match}: [\n\t{\n\t\t¦\n\t}\n] }`), { before: '', after: '', extraReplaceLength: 0 });
	assert.deepEqual(surroundingsAt(`{ ${match}: [\n\t{¦\n\t}\n] }`), { before: ' ', after: '', extraReplaceLength: 0 });
});
