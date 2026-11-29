#!/usr/bin/env node
// Generates the error code reference from data/error-codes.yaml and the Jolt source.
//
// Outputs (all gitignored, regenerated before every dev/build):
//   src/content/docs/reference/errors/index.md        the overview of every code
//   src/content/docs/reference/errors/<code>.md       one page per code, e.g. jlt562.md
//   src/generated/errors-sidebar.json                 sidebar groups, read by astro.config.mjs
//   src/generated/error-examples.json                 examples that raise each code, for ErrorExampleTests
//
// The codes, their names and their message templates come from the Jolt source, so the pages can't drift from it:
//   Jolt/Exceptions/ExceptionCode.cs    each code's JLT number, ExceptionCode name and group (Parsing, Resolution,
//                                       Execution), and whether it's obsolete
//   Jolt/Exceptions/Error.cs            each code's message template, and the exception type it's created as
//   Jolt/**/*.cs                        where each code is raised, to tell unused and validation-only codes apart
//
// The language server links each diagnostic to its code's page, so keep the page URLs (reference/errors/<code>/) stable.
//
// Run directly with `npm run generate`.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parse } from 'yaml';
import { encodeState } from '../src/components/playground/share.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoRoot = path.resolve(root, '..');
const dataFile = path.join(root, 'data/error-codes.yaml');
const methodsFile = path.join(root, 'data/methods.yaml');
const contentDir = path.join(root, 'src/content/docs');
const pagesDir = path.join(contentDir, 'reference/errors');
const generatedDir = path.join(root, 'src/generated');

const joltDir = path.join(repoRoot, 'Jolt');
const exceptionCodeFile = path.join(joltDir, 'Exceptions/ExceptionCode.cs');
const errorFile = path.join(joltDir, 'Exceptions/Error.cs');
const validatorFile = path.join(joltDir, 'JoltTransformerValidator.cs');

const REPO_EDIT_URL = 'https://github.com/Norhaven/Jolt/edit/main/docs/data/error-codes.yaml';

// Code pages live at /reference/errors/<code>/, so this reaches the site root.
const SITE_ROOT_FROM_CODE_PAGE = '../../../';

// The groups in ExceptionCode.cs, marked by comments such as "// Parsing".
const GROUPS = {
	Parsing: { label: 'Parsing', range: 'JLT1xx', description: 'The expression couldn\'t be read. These are found without a source document, so `Validate()` and the VS Code extension report them.' },
	Resolution: { label: 'Method resolution', range: 'JLT3xx', description: 'An external method\'s registration couldn\'t be resolved when the transformer was created.' },
	Execution: { label: 'Execution', range: 'JLT5xx', description: 'The transformer is used in a way that isn\'t allowed, or the data it was given can\'t be transformed as written.' },
};

// The dictionaries in Error.cs, and the exception type that each one's codes are created as.
const MESSAGE_KINDS = {
	_parsingErrorsByCode: 'JoltParsingException',
	_resolutionErrorsByCode: 'JoltMethodResolutionException',
	_executionErrorsByCode: 'JoltExecutionException',
};

const errors = [];

// ── Read the Jolt source ─────────────────────────────────────────────

const read = (file) => fs.readFileSync(file, 'utf8').replace(/^﻿/, '');

function readExceptionCodes() {
	const codes = [];
	let group;
	let description;
	let obsolete = false;

	for (const rawLine of read(exceptionCodeFile).split(/\r?\n/)) {
		const line = rawLine.trim();
		const groupComment = /^\/\/\s*(\w+)\s*$/.exec(line);
		if (groupComment && groupComment[1] in GROUPS) {
			group = groupComment[1];
			continue;
		}
		if (line.startsWith('//')) continue;

		const descriptionAttribute = /^\[Description\("(JLT\d+)"\)\]$/.exec(line);
		if (descriptionAttribute) {
			description = descriptionAttribute[1];
			continue;
		}
		if (/^\[Obsolete\b/.test(line)) {
			obsolete = true;
			continue;
		}

		const member = /^([A-Z]\w*)\s*,?$/.exec(line);
		if (member) {
			if (!description) errors.push(`ExceptionCode.${member[1]} has no [Description("JLT...")] attribute`);
			else codes.push({ code: description, name: member[1], group, obsolete });
			description = undefined;
			obsolete = false;
		}
	}

	return codes;
}

function readMessages() {
	const messages = new Map();
	let kind;

	for (const line of read(errorFile).split(/\r?\n/)) {
		const dictionary = /Dictionary<ExceptionCode, string>\s+(\w+)\s*=/.exec(line);
		if (dictionary) {
			kind = MESSAGE_KINDS[dictionary[1]];
			continue;
		}

		const entry = /^\s*\[ExceptionCode\.(\w+)\]\s*=\s*("(?:[^"\\]|\\.)*")\s*,?\s*$/.exec(line);
		if (entry && kind) {
			const existing = messages.get(entry[1]) ?? { template: JSON.parse(entry[2]), kinds: [] };
			existing.kinds.push(kind);
			messages.set(entry[1], existing);
		}
	}

	return messages;
}

// Where each code is used, other than where it's defined and given its message.
function readUsages() {
	const usages = new Map();
	const definitions = new Set([exceptionCodeFile, errorFile].map((x) => path.resolve(x)));

	for (const relative of fs.readdirSync(joltDir, { recursive: true })) {
		const file = path.resolve(joltDir, relative);
		if (!file.endsWith('.cs') || definitions.has(file) || /[\\/](bin|obj)[\\/]/.test(file)) continue;

		for (const match of read(file).matchAll(/ExceptionCode\.(\w+)\b/g)) {
			if (!usages.has(match[1])) usages.set(match[1], new Set());
			usages.get(match[1]).add(file);
		}
	}

	return usages;
}

const sourceCodes = readExceptionCodes();
const messages = readMessages();
const usages = readUsages();
const sourceByCode = new Map(sourceCodes.map((x) => [x.code, x]));

// ── Load and validate ────────────────────────────────────────────────

const data = parse(fs.readFileSync(dataFile, 'utf8'));
const entries = data.codes ?? [];

const methodNames = new Map(
	(parse(fs.readFileSync(methodsFile, 'utf8')).methods ?? []).map((m) => [String(m.name).toLowerCase(), m.name]),
);

const documented = new Map();
for (const e of entries) {
	const where = `code "${e.code ?? '(no code)'}"`;
	for (const field of ['code', 'name', 'summary', 'fix']) {
		if (e[field] === undefined) errors.push(`${where}: missing required field "${field}"`);
	}
	if (e.code && documented.has(e.code)) errors.push(`${where}: duplicate code`);
	if (e.code) documented.set(e.code, e);

	const source = sourceByCode.get(e.code);
	if (e.code && !source) {
		errors.push(`${where}: not a Jolt error code (it isn't in Jolt/Exceptions/ExceptionCode.cs)`);
		continue;
	}
	if (source && e.name !== source.name) errors.push(`${where}: name is "${e.name}" here but ExceptionCode.${source.name} in the source`);

	const isUsed = usages.has(source?.name);
	if (source && (e.unused === true) === isUsed) {
		errors.push(isUsed
			? `${where}: marked unused, but Jolt raises it (remove "unused: true")`
			: `${where}: Jolt doesn't raise it anywhere (add "unused: true")`);
	}

	const ex = e.example;
	if (ex) {
		const runnable = ['source', 'transformer'].filter((k) => ex[k] !== undefined).length;
		if (ex.expression === undefined && runnable !== 2) {
			errors.push(`${where}: example needs either "expression" or both "source" and "transformer"`);
		}
		if (ex.expression !== undefined && runnable) errors.push(`${where}: example has both "expression" and "source"/"transformer"`);
		if (ex.fixed !== undefined && ex.transformer === undefined) errors.push(`${where}: example has "fixed" without "transformer"`);
		if (ex.fixedExpression !== undefined && ex.expression === undefined) errors.push(`${where}: example has "fixedExpression" without "expression"`);
	}

	for (const link of e.see ?? []) {
		if (resolveLink(link) === undefined) errors.push(`${where}: see link "${link}" doesn't match a library method or a page`);
	}
}

for (const source of sourceCodes) {
	if (!documented.has(source.code)) {
		errors.push(`${source.code} (ExceptionCode.${source.name}) is not documented (add it to data/error-codes.yaml)`);
	}
	if (!source.group) errors.push(`${source.code} isn't under a group comment (${Object.keys(GROUPS).join(', ')}) in ExceptionCode.cs`);
	if (!messages.has(source.name)) errors.push(`${source.code} (ExceptionCode.${source.name}) has no message in Jolt/Exceptions/Error.cs`);
}

if (errors.length) {
	console.error(`data/error-codes.yaml has ${errors.length} problem(s):\n  - ${errors.join('\n  - ')}`);
	process.exit(1);
}

// ── Helpers ──────────────────────────────────────────────────────────

const slugOf = (code) => code.toLowerCase();
const cell = (text) => String(text ?? '').replace(/\|/g, '\\|').replace(/\r?\n/g, ' ');
const yamlString = (text) => JSON.stringify(String(text)); // JSON strings are valid YAML scalars
const fence = (lang, code, title) => `\`\`\`${lang}${title ? ` title="${title}"` : ''}\n${code}\n\`\`\``;
// Placeholders read as an ellipsis, e.g. "Attempted to use undeclared variable '…'".
const messageText = (template) => template.replace(/\{\d+\}/g, '…');
function pageExists(slug) {
	return ['.md', '.mdx'].some((ext) => fs.existsSync(path.join(contentDir, `${slug}${ext}`)));
}

// A "see" link: a library method (#name), the generated library index, or a page under src/content/docs.
function resolveLink(link) {
	const text = String(link);
	if (text.startsWith('#')) {
		const name = methodNames.get(text.slice(1).toLowerCase());
		return name && { label: `\`#${name}\``, href: `${SITE_ROOT_FROM_CODE_PAGE}reference/library/${name.toLowerCase()}/` };
	}
	if (text === 'reference/library') return { label: 'Library reference', href: `${SITE_ROOT_FROM_CODE_PAGE}reference/library/` };
	if (!pageExists(text)) return undefined;
	return { label: titleOf(text), href: `${SITE_ROOT_FROM_CODE_PAGE}${text}/` };
}

function titleOf(slug) {
	const file = ['.md', '.mdx'].map((ext) => path.join(contentDir, `${slug}${ext}`)).find((x) => fs.existsSync(x));
	const title = /^title:\s*(.+)$/m.exec(read(file))?.[1]?.trim().replace(/^["']|["']$/g, '');
	return title ?? slug;
}

// Pretty JSON that keeps short arrays/objects on one line, as in the library reference.
const INLINE_WIDTH = 72;
function inline(value) {
	if (Array.isArray(value)) return value.length ? `[ ${value.map(inline).join(', ')} ]` : '[]';
	if (value && typeof value === 'object') {
		const items = Object.entries(value);
		return items.length ? `{ ${items.map(([k, v]) => `${JSON.stringify(k)}: ${inline(v)}`).join(', ')} }` : '{}';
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
	const items = Object.entries(value);
	if (!items.length) return '{}';
	return `{\n${items.map(([k, v]) => `${inner}${JSON.stringify(k)}: ${json(v, depth + 1)}`).join(',\n')}\n${pad}}`;
}

// How a code reaches you: the exception type it's thrown as, or only as a validation issue.
function raisedAs(source) {
	const files = usages.get(source.name) ?? new Set();
	const validatorOnly = files.size > 0 && [...files].every((x) => x === path.resolve(validatorFile));
	if (validatorOnly) return `<span><strong>Reported by</strong> <code>Validate()</code> only</span>`;
	return `<span><strong>Raised as</strong> ${messages.get(source.name).kinds.map((x) => `<code>${x}</code>`).join(' or ')}</span>`;
}

// ── Code pages ───────────────────────────────────────────────────────

async function renderCode(e) {
	const source = sourceByCode.get(e.code);
	const message = messages.get(source.name);
	const out = [];

	out.push('---');
	out.push(`title: ${yamlString(e.code)}`);
	out.push(`description: ${yamlString(e.summary.replace(/`/g, ''))}`);
	out.push(`editUrl: ${REPO_EDIT_URL}`);
	out.push('---');
	out.push('');
	out.push('<!-- Generated from data/error-codes.yaml by scripts/generate-error-codes.mjs. Do not edit. -->');
	out.push('');
	out.push(e.summary);
	out.push('');

	const meta = [
		`<span><strong>Name</strong> <code>ExceptionCode.${source.name}</code></span>`,
		`<span><strong>Group</strong> ${GROUPS[source.group].label}</span>`,
	];
	if (!e.unused) meta.push(raisedAs(source));
	out.push(`<div class="jolt-meta">${meta.join('')}</div>`);
	out.push('');

	if (e.unused) {
		out.push(':::note[Not currently raised]');
		out.push(source.obsolete
			? 'This code is obsolete. Jolt no longer raises it, and it is kept so that code which refers to it still compiles.'
			: 'Jolt defines this code but doesn\'t currently raise it. It\'s documented here in case it\'s raised by another version of Jolt.');
		out.push(':::');
		out.push('');
	}
	if (e.internal) {
		out.push(':::caution[Internal error]');
		out.push('This code points to a problem inside Jolt rather than in your transformer or application.');
		out.push(':::');
		out.push('');
	}

	out.push('## Message');
	out.push('');
	out.push(`> ${e.message ?? messageText(message.template)}`);
	out.push('');

	if (e.details) {
		out.push(String(e.details).trim());
		out.push('');
	}

	out.push('## How to fix it');
	out.push('');
	out.push(String(e.fix).trim());
	out.push('');

	const ex = e.example;
	if (ex) {
		out.push('## Example');
		out.push('');
		if (ex.expression !== undefined) {
			out.push(fence('jolt-expr', ex.expression, `Raises ${e.code}`));
			if (ex.fixedExpression !== undefined) {
				out.push('');
				out.push(fence('jolt-expr', ex.fixedExpression, 'Fixed'));
			}
		} else {
			out.push(fence('json', json(ex.source), 'source.json'));
			out.push('');
			out.push(fence('jolt', json(ex.transformer), `Raises ${e.code}`));
			out.push('');
			const hash = await encodeState({ source: json(ex.source), transformer: json(ex.transformer) });
			out.push(`[Try it in the playground →](${SITE_ROOT_FROM_CODE_PAGE}playground/#${hash})`);
			if (ex.fixed !== undefined) {
				out.push('');
				out.push(fence('jolt', json(ex.fixed), 'Fixed'));
			}
		}
		out.push('');
	}

	if (e.see?.length) {
		out.push('## See also');
		out.push('');
		out.push(e.see.map(resolveLink).map((x) => `[${x.label}](${x.href})`).join(' · '));
		out.push('');
	}

	return out.join('\n');
}

// ── Index page ───────────────────────────────────────────────────────

function renderIndex() {
	const out = [];
	out.push('---');
	out.push('title: Error codes');
	out.push(`description: ${yamlString(`What each of Jolt's ${sourceCodes.length} error codes means, and how to fix it.`)}`);
	out.push(`editUrl: ${REPO_EDIT_URL}`);
	out.push('---');
	out.push('');
	out.push('<!-- Generated from data/error-codes.yaml by scripts/generate-error-codes.mjs. Do not edit. -->');
	out.push('');
	out.push('Every error that Jolt raises has a code, such as `JLT562`. It appears:');
	out.push('');
	out.push('- in the VS Code extension\'s Problems panel, where it links to its page here,');
	out.push('- as the `Code` of each [`ValidationIssue`](../../host/validation/) that `Validate()` returns,');
	out.push('- as the `Code` of a `JoltException` in your application, as an `ExceptionCode` value whose `[Description]` is the code,');
	out.push('- and as `@e.code` in a [`#try`](../library/try/) fallback, so a transformer can [handle particular errors](../../guide/error-handling/#inspecting-the-error).');
	out.push('');
	out.push('An error raised inside a method, including a library method, reaches your application as [`JLT541`](jlt541/), with the method\'s own error as its inner exception.');
	out.push('');
	for (const [group, info] of Object.entries(GROUPS)) {
		const inGroup = sourceCodes.filter((x) => x.group === group);
		if (!inGroup.length) continue;
		out.push(`## ${info.label} (${info.range})`);
		out.push('');
		out.push(info.description);
		out.push('');
		out.push('| Code | Description |');
		out.push('| ---- | ----------- |');
		for (const source of inGroup) {
			const e = documented.get(source.code);
			const note = e.unused ? ' *(not currently raised)*' : e.internal ? ' *(internal)*' : '';
			out.push(`| [${source.code}](${slugOf(source.code)}/) | ${cell(e.summary)}${note} |`);
		}
		out.push('');
	}
	out.push('Found an error that isn\'t explained well here? [Raise an issue](https://github.com/Norhaven/Jolt/issues/new/choose).');
	out.push('');
	return out.join('\n');
}

// ── Write everything ─────────────────────────────────────────────────

fs.rmSync(pagesDir, { recursive: true, force: true });
fs.mkdirSync(pagesDir, { recursive: true });
fs.mkdirSync(generatedDir, { recursive: true });

fs.writeFileSync(path.join(pagesDir, 'index.md'), renderIndex());
for (const source of sourceCodes) {
	fs.writeFileSync(path.join(pagesDir, `${slugOf(source.code)}.md`), await renderCode(documented.get(source.code)));
}

const sidebar = Object.entries(GROUPS)
	.map(([group, info]) => ({
		label: `${info.label} (${info.range})`,
		collapsed: true,
		items: sourceCodes
			.filter((x) => x.group === group)
			.map((x) => ({ label: x.code, slug: `reference/errors/${slugOf(x.code)}` })),
	}))
	.filter((x) => x.items.length);
fs.writeFileSync(path.join(generatedDir, 'errors-sidebar.json'), JSON.stringify(sidebar, null, 2));

const errorExamples = sourceCodes
	.map((source) => ({ source, example: documented.get(source.code).example }))
	.filter((x) => x.example?.transformer !== undefined)
	.map(({ source, example }) => ({
		code: source.code,
		name: source.name,
		source: example.source,
		transformer: example.transformer,
		fixed: example.fixed,
	}));
fs.writeFileSync(path.join(generatedDir, 'error-examples.json'), JSON.stringify(errorExamples, null, 2));

console.log(`Generated ${sourceCodes.length} error code pages, ${errorExamples.length} executable error examples.`);
