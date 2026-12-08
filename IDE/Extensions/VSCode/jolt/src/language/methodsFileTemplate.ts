import { applyEdits, modify, Node, parse, parseTree, ParseError } from 'jsonc-parser';
import { forEachOutsideLiterals, getStringContent } from './context';
import { inferParameters, MethodsFileEntry, MethodsFileParameter } from './quickFixes';
import { getAllTransformerReferences } from './transformerReferences';

/** A transformer to look for unlisted names in, with the names that the methods files applying to it already list. */
export interface TransformerToDescribe {
	text: string;
	/** The names that call the listed methods: each one's name, and also its qualified name when it's in a namespace. */
	listedMethods?: ReadonlySet<string>;
	listedTransformers?: ReadonlySet<string>;
}

/** The custom methods and transformers that transformers use but no methods file lists, sorted by name. */
export interface UnlistedNames {
	methods: MethodsFileEntry[];
	transformers: string[];
}

// A method in a namespace may be called by its qualified name (e.g. "acme.reverse").
const identifier = /[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)*/y;
const defaultIndentation = 4;

/**
 * Finds the methods that transformers call which aren't standard library methods or listed by an applicable methods
 * file, with their parameters inferred from a call (preferring one that isn't piped, whose arguments are all written),
 * and the transformers that #transformWith calls name that aren't listed either.
 */
export function findUnlistedNames(transformers: readonly TransformerToDescribe[], libraryMethods: ReadonlySet<string>): UnlistedNames {
	const methods = new Map<string, { parameters: MethodsFileParameter[]; isPiped: boolean }>();
	const transformerNames = new Set<string>();

	for (const transformer of transformers) {
		for (const call of findCalls(transformer.text)) {
			if (libraryMethods.has(call.name) || transformer.listedMethods?.has(call.name)) {
				continue;
			}

			const known = methods.get(call.name);

			if (!known || (known.isPiped && !call.isPiped)) {
				// A piped call's first argument is the value piped into it.
				const parameters = call.isPiped ? [{ name: 'arg', kind: 'value' as const }, ...call.parameters] : call.parameters;

				methods.set(call.name, { parameters: parameters.map((x, i) => ({ ...x, name: `arg${i + 1}` })), isPiped: call.isPiped });
			}
		}

		for (const reference of getAllTransformerReferences(transformer.text)) {
			if (reference.name && !transformer.listedTransformers?.has(reference.name)) {
				transformerNames.add(reference.name);
			}
		}
	}

	return {
		methods: [...methods].sort(([a], [b]) => a.localeCompare(b)).map(([name, x]) => ({ ...toNameAndNamespace(name), description: '', parameters: x.parameters })),
		transformers: [...transformerNames].sort((a, b) => a.localeCompare(b))
	};
}

/**
 * Creates the text of a new methods file listing the given names, along with where to put the cursor: the first
 * method's description to fill in, or else within the empty "methods" array.
 */
export function createMethodsFileText(names: UnlistedNames, eol = '\n'): { text: string; cursorOffset: number } {
	const file: Record<string, unknown> = {};

	// An empty list of transformers would report every #transformWith call, so it's only given when there are some.
	if (names.transformers.length > 0) {
		file.transformers = names.transformers;
	}

	file.methods = names.methods;

	const text = JSON.stringify(file, undefined, defaultIndentation).replace(/\n/g, eol) + eol;
	const description = text.indexOf('"description": ""');
	const cursorOffset = description >= 0 ? description + '"description": "'.length : text.indexOf('[]') + 1;

	return { text, cursorOffset };
}

/**
 * Adds the given names to an existing methods file, keeping its formatting, or returns undefined when it isn't valid
 * JSON (and so can't be safely changed). Names that the file already has (e.g. in changes not yet saved) are left out.
 */
export function addToExistingMethodsFile(text: string, names: UnlistedNames): string | undefined {
	const errors: ParseError[] = [];
	const root = parseTree(text, errors, { allowTrailingComma: true });

	if (errors.length > 0 || root?.type !== 'object') {
		return undefined;
	}

	const indentation = /\n([ \t]+)\S/.exec(text)?.[1];
	const formattingOptions = {
		insertSpaces: !indentation?.startsWith('\t'),
		tabSize: indentation && !indentation.startsWith('\t') ? indentation.length : defaultIndentation,
		eol: text.includes('\r\n') ? '\r\n' : '\n'
	};
	const file = parse(text, [], { allowTrailingComma: true }) as { methods?: unknown; transformers?: unknown };
	const has = (list: unknown, name: string, namespace?: string) => Array.isArray(list) && list.some(x => x === name
		|| (typeof x === 'object' && x !== null && (x as { name?: unknown }).name === name && ((x as { namespace?: unknown }).namespace ?? undefined) === namespace));
	let result = text;

	for (const name of names.transformers.filter(x => !has(file.transformers, x))) {
		result = applyEdits(result, modify(result, ['transformers', -1], name, { formattingOptions }));
	}

	for (const method of names.methods.filter(x => !has(file.methods, x.name, x.namespace))) {
		result = applyEdits(result, modify(result, ['methods', -1], method, { formattingOptions }));
	}

	return result;
}

/** The method calls in a transformer's expressions, with the parameters inferred from each one's arguments. */
function findCalls(text: string): { name: string; parameters: MethodsFileParameter[]; isPiped: boolean }[] {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const calls: { name: string; parameters: MethodsFileParameter[]; isPiped: boolean }[] = [];

	const visit = (node: Node) => {
		if (node.type === 'string') {
			const content = getStringContent(text, node);

			forEachOutsideLiterals(content, i => {
				const isHash = content[i] === '#';
				const pipe = /^\??->\s*#?/.exec(content.slice(i));

				if (!isHash && !pipe) {
					return;
				}

				const nameStart = isHash ? i + 1 : i + pipe![0].length;

				identifier.lastIndex = nameStart;
				const name = identifier.exec(content)?.[0];

				if (!name || !/^\s*\(/.test(content.slice(nameStart + name.length))) {
					return;
				}

				const isPiped = pipe !== null || /\??->\s*$/.test(content.slice(0, i));

				calls.push({ name, parameters: inferParameters(content.slice(nameStart + name.length)), isPiped });

				return nameStart + name.length - 1;
			});
		}

		node.children?.forEach(visit);
	};

	if (root) {
		visit(root);
	}

	return calls;
}

/** Splits a qualified name (e.g. "acme.reverse") into the method's name and the namespace before its last dot. */
function toNameAndNamespace(name: string): { name: string; namespace?: string } {
	const separator = name.lastIndexOf('.');

	return separator > 0 ? { name: name.slice(separator + 1), namespace: name.slice(0, separator) } : { name };
}
