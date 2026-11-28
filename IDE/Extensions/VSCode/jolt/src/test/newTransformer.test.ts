import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { createTransformerFiles, normalizeTransformerName, validateTransformerName } from '../language/newTransformer';

test('a transformer\'s name is used without the file name ending that may be typed with it', () => {
	assert.equal(normalizeTransformerName('  orders '), 'orders');
	assert.equal(normalizeTransformerName('orders.jolt.json'), 'orders');
	assert.equal(normalizeTransformerName('orders.jolt.jsonc'), 'orders');
	assert.equal(normalizeTransformerName('Orders.JSON'), 'Orders');
});

test('a transformer\'s name must be a new file name', () => {
	assert.equal(validateTransformerName('orders', ['other.jolt.json']), undefined);
	assert.match(validateTransformerName(' ', []) ?? '', /Enter a name/);
	assert.match(validateTransformerName('a/b', []) ?? '', /can't contain/);
	assert.match(validateTransformerName('con', []) ?? '', /can't be used as a file name/);
	assert.match(validateTransformerName('Orders.jolt.json', ['orders.jolt.json']) ?? '', /orders\.jolt\.json already exists/i);
	// Either kind of transformer file takes the name, since both would share its preview inputs.
	assert.match(validateTransformerName('orders', ['orders.jolt.jsonc']) ?? '', /orders\.jolt\.jsonc already exists/i);
	assert.equal(validateTransformerName('orders', ['orders.json', 'orders.jsonc']), undefined);
});

test('the sample transformer and input file are JSON, written with the given line endings', () => {
	const files = createTransformerFiles('\r\n');

	assert.equal(files.inputFileName, 'example.input.json');
	assert.equal(createTransformerFiles('\n', '.input.jsonc').inputFileName, 'example.input.jsonc');
	assert.ok(files.transformer.endsWith('}\r\n'));
	assert.ok(!/[^\r]\n/.test(files.transformer));

	const transformer = JSON.parse(files.transformer);
	const input = JSON.parse(files.input);

	assert.equal(transformer.customer, '#valueOf($.customer.name)->#toUpperCase()');
	assert.equal(input.input.order.items.length, 2);
	assert.deepEqual(input.mocks, {});
});
