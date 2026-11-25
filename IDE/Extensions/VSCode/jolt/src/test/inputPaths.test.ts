import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import {
	formatPathName,
	formatValue,
	getAllPathReferences,
	getMissingPaths,
	getPathCompletionContext,
	getPathReferenceAt,
	getPropertyCompletions,
	InputDocument,
	readInputDocument,
	resolvePath
} from '../language/inputPaths';

const cursor = '¦';

function input(name: string, source: unknown): InputDocument {
	return readInputDocument(name, JSON.stringify({ input: source, mocks: {} }, undefined, 4));
}

function valuesOf(inputDocument: InputDocument, transformer: string, segmentCount?: number): string[] | undefined {
	const path = getAllPathReferences(transformer)[0];
	const [result] = resolvePath(path, [inputDocument], segmentCount);

	return result.values?.map(x => formatValue(inputDocument, x));
}

function completionsAt(textWithCursor: string, inputs: InputDocument[]): string[] | undefined {
	const context = getPathCompletionContext(textWithCursor.replace(cursor, ''), textWithCursor.indexOf(cursor));

	return context && getPropertyCompletions(context.path, inputs).map(x => x.name);
}

const order = input('order', {
	order: {
		country: 'DE',
		'first-name': 'Ada',
		total: 12.50,
		items: [{ sku: 'a', lines: [{ qty: 1 }] }, { sku: 'b', lines: [{ qty: 2 }, { qty: 3 }] }]
	},
	lines: [{ qty: 99 }]
});

test('finds the paths in expressions, outside of string literals', () => {
	const paths = getAllPathReferences('{ "a": "#valueOf($.order.country)", "b": "\'$.notAPath\'", "c": "($.x*2) + $[\'y z\'][0]", "d": "US$.5" }');

	assert.deepEqual(paths.map(x => x.text), ['$.order.country', '$.x', '$[\'y z\'][0]']);
	assert.deepEqual(paths[2].segments.map(x => x.kind), ['name', 'index']);
});

test('reads wildcards and marks filters, slices and recursive descent as complex', () => {
	const kinds = (expression: string) => getAllPathReferences(JSON.stringify({ a: expression }))[0].segments.map(x => x.kind);

	assert.deepEqual(kinds('$.items[*].sku'), ['name', 'wildcard', 'name']);
	assert.deepEqual(kinds('$.items.*'), ['name', 'wildcard']);
	assert.deepEqual(kinds('$.items[?(@.price > 1)].sku'), ['name', 'complex', 'name']);
	assert.deepEqual(kinds('$.items[0:2]'), ['name', 'complex']);
	assert.deepEqual(kinds('$..sku'), ['complex']);
	assert.deepEqual(kinds('$.items[-1]'), ['name', 'index']);
});

test('resolves names, indexes and wildcards against the input', () => {
	assert.deepEqual(valuesOf(order, '{ "a": "$.order.country" }'), ['"DE"']);
	assert.deepEqual(valuesOf(order, '{ "a": "$[\'order\'][\'first-name\']" }'), ['"Ada"']);
	assert.deepEqual(valuesOf(order, '{ "a": "$.order.items[-1].sku" }'), ['"b"']);
	assert.deepEqual(valuesOf(order, '{ "a": "$.order.items[*].sku" }'), ['"a"', '"b"']);
	assert.deepEqual(valuesOf(order, '{ "a": "$.order.nickname" }'), []);
	assert.equal(valuesOf(order, '{ "a": "$.order.items[?(@.sku == \'a\')]" }'), undefined);
	// A number is shown as written.
	assert.deepEqual(valuesOf(readInputDocument('n', '{ "input": { "n": 12.50 } }'), '{ "a": "$.n" }'), ['12.50']);
});

test('resolves the first segments of a path', () => {
	assert.deepEqual(valuesOf(order, '{ "a": "$.order.country" }', 1)?.map(x => x.startsWith('{')), [true]);
});

test('a loop\'s source is looked for in the enclosing loop\'s elements first', () => {
	const transformer = '{ "#foreach(@x in $.order.items) into \'a\'": [ { "#foreach(@y in $.lines) into \'b\'": [ { "q": "@y.qty" } ], "c": "$.lines" } ] }';
	const paths = getAllPathReferences(transformer);
	const [inner, other] = [paths.find(x => x.isLoopSource && x.loops.length === 1)!, paths.find(x => !x.isLoopSource)!];

	assert.deepEqual(resolvePath(inner, [order])[0].values?.map(x => formatValue(order, x).replace(/\s/g, '')), ['[{"qty":1}]', '[{"qty":2},{"qty":3}]']);
	// Any other path starts from the source document, even within a loop.
	assert.deepEqual(resolvePath(other, [order])[0].values?.map(x => formatValue(order, x).replace(/\s/g, '')), ['[{"qty":99}]']);
});

test('a loop\'s source falls back to the source document, and is unknown within a loop over a variable', () => {
	const fallback = getAllPathReferences('{ "#foreach(@x in $.order.items) into \'a\'": [ { "#foreach(@y in $.order.items) into \'b\'": [] } ] }')
		.find(x => x.loops.length === 1)!;

	// The items have no "order" property, so the items array is found in the source document.
	assert.deepEqual(resolvePath(fallback, [order])[0].values?.map(x => [x.type, x.children?.length]), [['array', 2]]);

	const unknown = getAllPathReferences('{ "#foreach(@x in @items) into \'a\'": [ { "#foreach(@y in $.lines) into \'b\'": [] } ] }')[0];

	assert.deepEqual(unknown.loops, [undefined]);
	assert.equal(resolvePath(unknown, [order])[0].values, undefined);
});

test('finds the path and segment at an offset', () => {
	const text = '{ "a": "#valueOf($.order.country)" }';
	const found = getPathReferenceAt(text, text.indexOf('order') + 2)!;

	assert.equal(found.path.text, '$.order.country');
	assert.equal(found.segmentIndex, 0);
	assert.equal(getPathReferenceAt(text, text.indexOf('$'))!.segmentIndex, undefined);
	assert.equal(getPathReferenceAt(text, text.indexOf('valueOf')), undefined);
});

test('completes the property names after a path from every input', () => {
	const other = input('other', { order: { coupon: 'X' } });

	assert.deepEqual(completionsAt('{ "a": "#valueOf($.¦" }', [order]), ['order', 'lines']);
	assert.deepEqual(completionsAt('{ "a": "#valueOf($.order.¦)" }', [order, other]), ['country', 'first-name', 'total', 'items', 'coupon']);
	assert.deepEqual(completionsAt('{ "a": "#valueOf($.order.co¦)" }', [order, other]), ['country', 'first-name', 'total', 'items', 'coupon']);
	assert.deepEqual(completionsAt('{ "a": "$.order.items[0].¦" }', [order]), ['sku', 'lines']);
	assert.deepEqual(completionsAt('{ "a": "$.order.items[*].¦" }', [order]), ['sku', 'lines']);
	assert.equal(completionsAt('{ "a": "\'$.¦" }', [order]), undefined);
	assert.equal(completionsAt('{ "a": "@x.¦" }', [order]), undefined);
});

test('the completion context covers the dot, so a name can be written in brackets', () => {
	const text = '{ "a": "$.order.fi" }';
	const context = getPathCompletionContext(text, text.indexOf('fi') + 2)!;

	assert.equal(context.path.text, '$.order');
	assert.equal(context.partialName, 'fi');
	assert.equal(text[context.replaceStart], '.');
	assert.equal(formatPathName('country'), '.country');
	assert.equal(formatPathName('first-name'), '[\'first-name\']');
	assert.equal(formatPathName('it\'s'), '[\'it\\\'s\']');
});

test('a loop\'s source is completed from the enclosing loop\'s elements and the source document', () => {
	assert.deepEqual(
		completionsAt('{ "#foreach(@x in $.order.items) into \'a\'": [ { "#foreach(@y in $.¦) into \'b\'": [] } ] }', [order]),
		['sku', 'lines', 'order']);
});

test('reports the paths that no input has a value at, from the first missing segment', () => {
	const other = input('other', { order: { country: 'US' } });
	const text = '{ "a": "$.order.country", "b": "$.order.nickname.first", "c": "$.lines[5]", "d": "$.missing" }';
	const missing = getMissingPaths(text, [order, other]);

	assert.deepEqual(missing.map(x => [x.path.text, x.segmentIndex]), [['$.order.nickname.first', 1], ['$.lines[5]', 1], ['$.missing', 0]]);
	assert.deepEqual(missing[0].inputs, ['order', 'other']);
});

test('doesn\'t report a path that some input has, or that may rightly be missing', () => {
	const other = input('other', { order: { nickname: 'Al' } });

	assert.deepEqual(getMissingPaths('{ "a": "$.order.nickname" }', [order, other]), []);
	assert.deepEqual(getMissingPaths([
		'{',
		'"a": "#exists($.nope)",',
		'"b": "#valueOf($.nope) ?? 1",',
		'"c": "$.nope?->#toUpper()",',
		'"d": "$.order.items[*].nope",',
		'"e": "$.order.items[?(@.x)]",',
		'"#foreach(@x in @v) into \'f\'": [ { "#foreach(@y in $.nope) into \'g\'": [] } ]',
		'}'
	].join('\n'), [order]), []);
	// Without any input documents, nothing can be said about the paths.
	assert.deepEqual(getMissingPaths('{ "a": "$.nope" }', []), []);
	assert.deepEqual(getMissingPaths('{ "a": "$.nope" }', [readInputDocument('broken', '{ "mocks": {} }')]), []);
});

test('a loop\'s source found in each element of the enclosing loop isn\'t reported', () => {
	assert.deepEqual(getMissingPaths('{ "#foreach(@x in $.order.items) into \'a\'": [ { "#foreach(@y in $.lines) into \'b\'": [] } ] }', [order]), []);
});
