#!/usr/bin/env node
// Generates the library reference from data/methods.yaml.
//
// Outputs (all gitignored, regenerated before every dev/build):
//   src/content/docs/reference/library/index.md      the "All methods" overview
//   src/content/docs/reference/library/<name>.md     one page per method
//   src/generated/library-sidebar.json               sidebar groups, read by astro.config.mjs
//   src/generated/doc-examples.json                  examples with source/transformer/output, for tests
//                                                    and the playground's example list
//   src/generated/method-index.json                  names, signatures and summaries for playground completions
//
// Run directly with `npm run generate`.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parse } from 'yaml';
import { encodeState } from '../src/components/playground/share.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const dataFile = path.join(root, 'data/methods.yaml');
const detailsDir = path.join(root, 'data/method-details');
const pagesDir = path.join(root, 'src/content/docs/reference/library');
const generatedDir = path.join(root, 'src/generated');

// The engine's registered library methods, generated from the Jolt assembly by IDE/Tools/Jolt.LanguageMetadata.
const libraryManifestFile = path.join(root, '../IDE/Extensions/VSCode/jolt/src/data/library-methods.json');

const REPO_EDIT_URL = 'https://github.com/Norhaven/Jolt/edit/main/docs/data/methods.yaml';

// Method pages live at /reference/library/<name>/, so this reaches the site root.
const PLAYGROUND_FROM_METHOD_PAGE = '../../../playground/';

// Offered first in playground completions.
const COMMON_METHODS = new Set(['valueOf', 'exists', 'if', 'foreach', 'select', 'where', 'sum', 'length', 'toString', 'joinWith']);

const VALID_IN = {
	'property-value': 'Property value',
	'property-name': 'Property name',
	statement: 'Statement',
	'match-case': 'Match case',
};

// The library manifest's validOn names for each validIn value.
const LIBRARY_VALID_ON = {
	propertyValue: 'property-value',
	propertyName: 'property-name',
	statementBlock: 'statement',
	matchBlock: 'match-case',
};

// ── Load and validate ────────────────────────────────────────────────

const data = parse(fs.readFileSync(dataFile, 'utf8'));
const library = fs.existsSync(libraryManifestFile)
	? new Map(JSON.parse(fs.readFileSync(libraryManifestFile, 'utf8')).methods.map((x) => [x.name, x]))
	: undefined;
const categories = data.categories ?? {};
const methods = data.methods ?? [];
const errors = [];

const byName = new Map();
for (const m of methods) {
	const where = `method "${m.name ?? '(unnamed)'}"`;
	for (const field of ['name', 'category', 'summary', 'signature', 'validIn']) {
		if (m[field] === undefined) errors.push(`${where}: missing required field "${field}"`);
	}
	if (m.name && byName.has(m.name.toLowerCase())) errors.push(`${where}: duplicate name`);
	if (m.name) byName.set(m.name.toLowerCase(), m);
	if (m.category && !(m.category in categories)) errors.push(`${where}: unknown category "${m.category}"`);
	if (m.returns?.type !== undefined) errors.push(`${where}: "returns.type" comes from the library's [return: JoltSupportedTypes] attribute, so remove it (a "returns.description" can stay)`);
	for (const v of m.validIn ?? []) {
		if (!(v in VALID_IN)) errors.push(`${where}: unknown validIn "${v}" (expected one of ${Object.keys(VALID_IN).join(', ')})`);
	}
	(m.examples ?? []).forEach((ex, i) => {
		const full = ['source', 'transformer', 'output'].filter((k) => ex[k] !== undefined);
		if (!ex.title) errors.push(`${where}: example ${i + 1} has no title`);
		if (ex.expression === undefined && full.length !== 3) {
			errors.push(`${where}: example ${i + 1} needs either "expression" or all of source/transformer/output`);
		}
	});
}
for (const m of methods) {
	for (const r of m.related ?? []) {
		if (!byName.has(String(r).toLowerCase())) errors.push(`method "${m.name}": related method "${r}" does not exist`);
	}
}
checkAgainstLibrary();

if (errors.length) {
	console.error(`data/methods.yaml has ${errors.length} problem(s):\n  - ${errors.join('\n  - ')}`);
	process.exit(1);
}

// ── Drift check ──────────────────────────────────────────────────────

// Compares methods.yaml with the methods the engine actually registers, read from the manifest that
// IDE/Tools/Jolt.LanguageMetadata generates from the Jolt assembly. A method missing from either side, or a
// different unsafe flag, is an error. A different validIn is only a warning, since the docs may deliberately
// list fewer places than the engine accepts.
function checkAgainstLibrary() {
	if (!library) {
		console.warn(`warning: ${path.relative(root, libraryManifestFile)} not found, skipping the check against the engine's methods`);
		return;
	}

	const documented = new Map(methods.filter((m) => m.name).map((m) => [m.name, m]));

	for (const name of library.keys()) {
		if (!documented.has(name)) errors.push(`library method "${name}" is not documented (add it to data/methods.yaml)`);
	}

	for (const [name, m] of documented) {
		const actual = library.get(name);
		if (!actual) {
			errors.push(`method "${name}": not a library method (check the name's casing, or remove it if the method no longer exists)`);
			continue;
		}
		if ((m.unsafe === true) !== actual.isUnsafe) {
			errors.push(`method "${name}": unsafe is ${m.unsafe === true} here but ${actual.isUnsafe} in the library`);
		}

		const expected = actual.validOn.map((x) => LIBRARY_VALID_ON[x] ?? x).sort();
		const given = [...(m.validIn ?? [])].sort();
		if (expected.join() !== given.join()) {
			console.warn(`warning: method "${name}": validIn is [${given.join(', ')}] but the library allows [${expected.join(', ')}]`);
		}
	}
}

// ── Helpers ──────────────────────────────────────────────────────────

const slugOf = (name) => name.toLowerCase();

// Formats the types of value a parameter accepts, from the library manifest, in the compact form the VS Code
// extension's signatures use: separated with " | ", with "anyOrNull" given as "any | null" and any other type as
// it's named (e.g. "string | number").
const formatTypes = (types) => types.flatMap((x) => (x === 'anyOrNull' ? ['any', 'null'] : [x])).join(' | ');

// Gives the types of value each of a method's parameters accepts, from the library manifest, keyed by the name the
// docs give the parameter, as the docs often name it differently (e.g. "pattern" for #is's "typeToCheckAgainst").
// Parameters are matched by position. Where the docs split one of the library's parameters into several (e.g.
// "source" and "@variable" for #match's "source as @variable"), the library's are matched with the docs' parameters
// that aren't variables, in order. Without docs parameters, the library's names are used.
function acceptedTypesOf(m) {
	const parameters = library?.get(m.name)?.parameters ?? [];
	const documented = m.parameters ?? [];
	const targets = !documented.length
		? parameters.map((x) => x.name)
		: documented.length === parameters.length
			? documented.map((x) => x.name)
			: documented.map((x) => x.name).filter((x) => !String(x).startsWith('@'));

	const accepted = new Map();
	parameters.forEach((x, i) => {
		if (!x.acceptedTypes?.length) return;
		if (targets[i] === undefined) {
			console.warn(`warning: method "${m.name}": no documented parameter to show what "${x.name}" accepts`);
			return;
		}
		accepted.set(targets[i], formatTypes(x.acceptedTypes));
	});
	return accepted;
}

// Gives what each of a method's parameters accepts on one line, e.g. "value: string | number, length: integer".
function acceptsText(m) {
	const accepted = acceptedTypesOf(m);
	return accepted.size ? [...accepted].map(([name, types]) => `${name}: ${types}`).join(', ') : undefined;
}

function escapeHtml(text) {
	return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}
// Pretty JSON that keeps short arrays/objects on one line, the way a person would write them.
// The top-level object always gets one property per line.
const INLINE_WIDTH = 72;
function inline(value) {
	if (Array.isArray(value)) return value.length ? `[ ${value.map(inline).join(', ')} ]` : '[]';
	if (value && typeof value === 'object') {
		const entries = Object.entries(value);
		return entries.length ? `{ ${entries.map(([k, v]) => `${JSON.stringify(k)}: ${inline(v)}`).join(', ')} }` : '{}';
	}
	return JSON.stringify(value);
}
function json(value, depth = 0) {
	const pad = '    '.repeat(depth);
	const inner = '    '.repeat(depth + 1);
	if (value === null || typeof value !== 'object') return JSON.stringify(value);
	const oneLine = inline(value);
	if (depth > 0 && pad.length + oneLine.length <= INLINE_WIDTH) return oneLine;
	if (Array.isArray(value)) {
		if (!value.length) return '[]';
		return `[\n${value.map((v) => inner + json(v, depth + 1)).join(',\n')}\n${pad}]`;
	}
	const entries = Object.entries(value);
	if (!entries.length) return '{}';
	return `{\n${entries.map(([k, v]) => `${inner}${JSON.stringify(k)}: ${json(v, depth + 1)}`).join(',\n')}\n${pad}}`;
}
const cell = (text) => String(text ?? '').replace(/\|/g, '\\|').replace(/\r?\n/g, ' ');
const yamlString = (text) => JSON.stringify(String(text)); // JSON strings are valid YAML scalars
const langFor = (code) => (/^\s*["{]/.test(code) ? 'jolt' : 'jolt-expr');
const fence = (lang, code, title) => `\`\`\`${lang}${title ? ` title="${title}"` : ''}\n${code}\n\`\`\``;
const validInText = (m) => m.validIn.map((v) => VALID_IN[v]).join(', ');
const sortByName = (a, b) => a.name.localeCompare(b.name, 'en', { sensitivity: 'base' });

// ── Playground links ─────────────────────────────────────────────────

// Every complete example (source, transformer and output) gets a "Try it" link that opens it in the playground.
const tryItLinks = new Map();
for (const m of methods) {
	for (const ex of m.examples ?? []) {
		if (ex.source === undefined) continue;
		const hash = await encodeState({ source: json(ex.source), transformer: json(ex.transformer) });
		tryItLinks.set(ex, `${PLAYGROUND_FROM_METHOD_PAGE}#${hash}`);
	}
}

// ── Method pages ─────────────────────────────────────────────────────

function renderMethod(m) {
	const out = [];

	out.push('---');
	out.push(`title: ${yamlString(`#${m.name}`)}`);
	out.push(`description: ${yamlString(m.summary)}`);
	out.push(`editUrl: ${REPO_EDIT_URL}`);
	out.push('---');
	out.push('');
	out.push('<!-- Generated from data/methods.yaml by scripts/generate-methods.mjs. Do not edit. -->');
	out.push('');
	out.push(m.summary);
	out.push('');
	out.push(fence(langFor(m.signature), m.signature));
	out.push('');

	const meta = [
		`<span><strong>Category</strong> ${categories[m.category]}</span>`,
		`<span><strong>Valid in</strong> ${validInText(m)}</span>`,
	];
	// What each parameter accepts is in the parameters table, or here when there's no table.
	const accepts = m.parameters?.length ? undefined : acceptsText(m);
	if (accepts) meta.push(`<span><strong>Accepts</strong> <code>${escapeHtml(accepts)}</code></span>`);
	if (m.unsafe) meta.push('<span><strong>Unsafe</strong> requires <code>WithUnsafeAllowed</code></span>');
	out.push(`<div class="jolt-meta">${meta.join('')}</div>`);
	out.push('');

	if (m.unsafe) {
		out.push(':::caution[Unsafe method]');
		out.push('This method is disabled unless you call `WithUnsafeAllowed()` on the `JoltOptions` passed to your transformer. Use it only with trusted input.');
		out.push(':::');
		out.push('');
	}

	if (m.parameters?.length) {
		out.push('## Parameters');
		out.push('');
		// "Type" is how a parameter is written (e.g. a path or a lambda), and "Accepts" the types of value it takes.
		const accepted = acceptedTypesOf(m);
		const hasAccepts = accepted.size > 0;
		out.push(hasAccepts ? '| Name | Type | Accepts | Description |' : '| Name | Type | Description |');
		out.push(hasAccepts ? '| ---- | ---- | ------- | ----------- |' : '| ---- | ---- | ----------- |');
		for (const p of m.parameters) {
			const name = `\`${cell(p.name)}\`${p.optional ? ' *(optional)*' : ''}`;
			const accepts = accepted.has(p.name) ? ` \`${cell(accepted.get(p.name))}\` |` : hasAccepts ? ' |' : '';
			out.push(`| ${name} | \`${cell(p.type)}\` |${accepts} ${cell(p.description)} |`);
		}
		out.push('');
	}

	// The types come from the library, and the docs may describe them further.
	const returnTypes = library?.get(m.name)?.returnTypes;
	if (returnTypes?.length || m.returns?.description) {
		out.push('## Returns');
		out.push('');
		const types = returnTypes?.length ? `\`${formatTypes(returnTypes)}\`` : '';
		const description = m.returns?.description ?? '';
		out.push(types && description ? `${types} — ${description}` : types || description);
		out.push('');
	}

	if (m.notes?.length) {
		out.push('## Notes');
		out.push('');
		for (const n of m.notes) out.push(`- ${n}`);
		out.push('');
	}

	if (m.examples?.length) {
		out.push('## Examples');
		out.push('');
		for (const ex of m.examples) {
			out.push(`### ${ex.title}`);
			out.push('');
			if (ex.expression !== undefined) {
				out.push(fence(langFor(ex.expression), ex.expression));
			} else {
				out.push(fence('json', json(ex.source), 'source.json'));
				out.push('');
				out.push(fence('jolt', json(ex.transformer), 'transformer.json'));
				out.push('');
				out.push(fence('json', json(ex.output), 'output.json'));
				out.push('');
				out.push(`[Try it in the playground →](${tryItLinks.get(ex)})`);
			}
			out.push('');
		}
	}

	const detailsFile = path.join(detailsDir, `${m.name}.md`);
	if (fs.existsSync(detailsFile)) {
		out.push('## Details');
		out.push('');
		out.push(fs.readFileSync(detailsFile, 'utf8').trim());
		out.push('');
	}

	if (m.related?.length) {
		out.push('## Related');
		out.push('');
		const links = m.related.map((r) => {
			const target = byName.get(String(r).toLowerCase());
			return `[\`#${target.name}\`](../${slugOf(target.name)}/)`;
		});
		out.push(links.join(' · '));
		out.push('');
	}

	return out.join('\n');
}

// ── Index page ───────────────────────────────────────────────────────

function renderIndex() {
	const out = [];
	out.push('---');
	out.push('title: Library reference');
	out.push(`description: ${yamlString(`All ${methods.length} built-in Jolt methods, grouped by category.`)}`);
	out.push(`editUrl: ${REPO_EDIT_URL}`);
	out.push('---');
	out.push('');
	out.push('<!-- Generated from data/methods.yaml by scripts/generate-methods.mjs. Do not edit. -->');
	out.push('');
	out.push(`Jolt ships with ${methods.length} built-in methods. Any of them can be called directly or [piped](../../guide/methods-and-piping/#piping) with \`->\`, and most accept either a JSON Path or a value. Range variables can be passed to nearly all of them.`);
	out.push('');
	out.push('**Valid in** says where a method can appear: in a property value, in a property name, as a statement inside a [`#using` block](../../guide/using-blocks/), or as a case inside a [`#match`](../../guide/pattern-matching/).');
	out.push('');
	for (const [key, label] of Object.entries(categories)) {
		const inCategory = methods.filter((m) => m.category === key).sort(sortByName);
		if (!inCategory.length) continue;
		out.push(`## ${label}`);
		out.push('');
		out.push('| Method | Description | Valid in |');
		out.push('| ------ | ----------- | -------- |');
		for (const m of inCategory) {
			const unsafe = m.unsafe ? ' *(unsafe)*' : '';
			out.push(`| [\`#${m.name}\`](${slugOf(m.name)}/) | ${cell(m.summary)}${unsafe} | ${validInText(m)} |`);
		}
		out.push('');
	}
	out.push('Missing a method you need? [Raise an issue](https://github.com/Norhaven/Jolt/issues/new/choose).');
	out.push('');
	return out.join('\n');
}

// ── Write everything ─────────────────────────────────────────────────

fs.rmSync(pagesDir, { recursive: true, force: true });
fs.mkdirSync(pagesDir, { recursive: true });
fs.mkdirSync(generatedDir, { recursive: true });

fs.writeFileSync(path.join(pagesDir, 'index.md'), renderIndex());
for (const m of methods) {
	fs.writeFileSync(path.join(pagesDir, `${slugOf(m.name)}.md`), renderMethod(m));
}

const sidebar = Object.entries(categories)
	.map(([key, label]) => ({
		label,
		collapsed: true,
		items: methods
			.filter((m) => m.category === key)
			.sort(sortByName)
			.map((m) => ({ label: m.name, slug: `reference/library/${slugOf(m.name)}` })),
	}))
	.filter((group) => group.items.length);
fs.writeFileSync(path.join(generatedDir, 'library-sidebar.json'), JSON.stringify(sidebar, null, 2));

const docExamples = methods.flatMap((m) =>
	(m.examples ?? [])
		.filter((ex) => ex.source !== undefined)
		.map((ex) => ({
			method: m.name,
			title: ex.title,
			source: ex.source,
			transformer: ex.transformer,
			output: ex.output,
		})),
);
fs.writeFileSync(path.join(generatedDir, 'doc-examples.json'), JSON.stringify(docExamples, null, 2));

const methodIndex = [...methods].sort(sortByName).map((m) => ({
	name: m.name,
	signature: m.signature,
	summary: m.summary,
	accepts: acceptsText(m),
	common: COMMON_METHODS.has(m.name) || undefined,
}));
fs.writeFileSync(path.join(generatedDir, 'method-index.json'), JSON.stringify(methodIndex, null, 2));

// The header logo lives at the repo root; copy it in when present.
const logo = path.resolve(root, '../JoltLogo.png');
if (fs.existsSync(logo)) {
	fs.mkdirSync(path.join(root, 'src/assets'), { recursive: true });
	fs.copyFileSync(logo, path.join(root, 'src/assets/jolt-logo.png'));
}

console.log(
	`Generated ${methods.length} method pages in ${Object.keys(categories).length} categories, ${docExamples.length} executable examples.`,
);
