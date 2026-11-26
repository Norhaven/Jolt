import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { getAllTransformerReferences, getTransformerReferenceAt } from '../language/transformerReferences';

const namesIn = (transformer: unknown) => getAllTransformerReferences(JSON.stringify(transformer)).map(x => x.name);

test('finds the transformer names given to #transformWith', () => {
	assert.deepEqual(namesIn({
		a: '#transformWith($.address, \'address\')',
		b: '#transformWith(#valueOf($.x, 1), \'person\', { \'p\': 1 })',
		c: '$.items[0]->#transformWith(\'item\')',
		d: '$.items->transformWith( \'piped\' )',
		e: '#merge(#transformWith($.a, \'inner\'), { \'x\': 1 })'
	}), ['address', 'person', 'item', 'piped', 'inner']);
});

test('only literal names are found, and not text that looks like a call', () => {
	assert.deepEqual(namesIn({
		a: '#transformWith($.address, @name)',
		b: '\'#transformWith($.a, \\\'quoted\\\')\'',
		c: '#transformWith($.address)',
		d: '#transformWith($.address, \'unfinished'
	}), []);
});

test('a name being typed in an unfinished call is found', () => {
	assert.deepEqual(namesIn({ a: '#transformWith($.address, \'addr\'' }), ['addr']);
});

test('finds the name at an offset, spanning just the name', () => {
	const text = '{ "a": "#transformWith($.address, \'address\')" }';
	const reference = getTransformerReferenceAt(text, text.indexOf('address\'') + 2)!;

	assert.equal(text.slice(reference.start, reference.end), 'address');
	assert.equal(getTransformerReferenceAt(text, text.indexOf('$.address')), undefined);
});
