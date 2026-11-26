import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { CalledTransformerHost, findCalledTransformers, maxCalledTransformers } from '../language/calledTransformers';

/** A host whose transformers are the given texts by URI, each found by the name before its suffix. */
function hostWith(files: Record<string, string>, contexts: Record<string, { methods?: string[] }> = {}): CalledTransformerHost & { lookups: string[] } {
	const lookups: string[] = [];

	return {
		lookups,
		findFiles: async (from, name) => {
			lookups.push(`${from}:${name}`);
			return Object.keys(files).filter(x => x.endsWith(`/${name}.jolt.json`) || x.endsWith(`/${name}-copy.jolt.json`));
		},
		readText: async uri => files[uri],
		getContext: async uri => contexts[uri],
		describe: uri => uri.replace('file:///', '')
	};
}

const transformer = (value: unknown) => JSON.stringify(value);

test('finds the transformers that #transformWith calls name, and those that their calls name in turn', async () => {
	const host = hostWith({
		'file:///parts/address.jolt.json': transformer({ country: '#transformWith($.country, \'country\')' }),
		'file:///parts/country.jolt.json': transformer({ name: '#valueOf($.name)' }),
		'file:///parts/unused.jolt.json': '{}'
	}, { 'file:///parts/address.jolt.json': { methods: ['lookupRegion'] } });

	const result = await findCalledTransformers('file:///orders.jolt.json', transformer({
		a: '#transformWith($.a, \'address\')',
		b: '#valueOf($.b)->#transformWith(\'address\')'
	}), host);

	assert.deepEqual(result.transformers.map(x => [x.name, x.uri, x.methods]), [
		['address', 'file:///parts/address.jolt.json', ['lookupRegion']],
		['country', 'file:///parts/country.jolt.json', undefined]
	]);
	assert.deepEqual(result.warnings, []);
	// Each name is only looked up once, from where it's first called.
	assert.deepEqual(host.lookups, ['file:///orders.jolt.json:address', 'file:///parts/address.jolt.json:country']);
});

test('follows calls back to the transformer itself, using its current text', async () => {
	const text = transformer({ children: '#transformWith($.children, \'tree\')' });
	const result = await findCalledTransformers('file:///tree.jolt.json', text, hostWith({ 'file:///tree.jolt.json': 'saved text' }));

	assert.deepEqual(result.transformers.map(x => [x.name, x.text]), [['tree', text]]);
});

test('notes the names without a file, with several files, or whose file can\'t be read', async () => {
	const host = hostWith({
		'file:///a/twice.jolt.json': '{}',
		'file:///b/twice-copy.jolt.json': '{}',
		'file:///gone.jolt.json': undefined as unknown as string
	});

	const result = await findCalledTransformers('file:///caller.jolt.json', transformer({
		a: '#transformWith($.a, \'missing\')',
		b: '#transformWith($.b, \'twice\')',
		c: '#transformWith($.c, \'gone\')'
	}), host);

	assert.deepEqual(result.transformers.map(x => x.uri), ['file:///a/twice.jolt.json']);
	assert.equal(result.warnings.length, 3);
	assert.match(result.warnings[0], /No file was found for the transformer 'missing'.*'missing\.jolt\.json'/);
	assert.match(result.warnings[1], /'twice' could be any of a\/twice\.jolt\.json, b\/twice-copy\.jolt\.json, so the preview runs a\/twice\.jolt\.json/);
	assert.match(result.warnings[2], /'gone' \(gone\.jolt\.json\) can't be read/);
});

test('stops following calls after the most transformers that are run', async () => {
	const files: Record<string, string> = {};

	for (let i = 0; i <= maxCalledTransformers; i++) {
		files[`file:///t${i}.jolt.json`] = transformer({ next: `#transformWith($.next, 't${i + 1}')` });
	}

	const result = await findCalledTransformers('file:///start.jolt.json', transformer({ a: '#transformWith($.a, \'t0\')' }), hostWith(files));

	assert.equal(result.transformers.length, maxCalledTransformers);
	assert.match(result.warnings.at(-1)!, new RegExp(`Only the first ${maxCalledTransformers} transformers`));
});
