import { Node, findNodeAtOffset, getNodeValue, parseTree } from 'jsonc-parser';
import { forEachOutsideLiterals, getStringContent, getStringContentStart, getStringLocation, isPropertyName } from './context';

/**
 * A step of a JSON Path. Names and indexes select one value, and a wildcard every element or property value. Anything
 * else (a filter, slice, union or recursive descent) is "complex", which is beyond what's worked out here.
 */
export type PathSegment =
	| { kind: 'name'; name: string; start: number; end: number }
	| { kind: 'index'; index: number; start: number; end: number }
	| { kind: 'wildcard'; start: number; end: number }
	| { kind: 'complex'; start: number; end: number };

export interface PathReference {
	/** The path as written, e.g. "$.order.items[0].sku". */
	text: string;
	/** The document offset of the "$". */
	start: number;
	/** The document offset just past the path. */
	end: number;
	segments: PathSegment[];
	/**
	 * Whether this is the source of a #foreach, which is looked for in the elements of the enclosing loops first,
	 * innermost first, and then in the source document. Any other path always starts from the source document.
	 */
	isLoopSource: boolean;
	/**
	 * The sources of the #foreach loops that the path is within, outermost first. Each is undefined when it isn't a
	 * path (e.g. a variable), so that its elements aren't known.
	 */
	loops: (PathSegment[] | undefined)[];
	/**
	 * Whether the expression expects that the path may have no value, e.g. #exists($.a), $.a ?? 'b' or $.a?->#f(), so
	 * that it's no surprise when no input has one.
	 */
	allowsMissing: boolean;
}

/** A preview input file's source document, which paths are resolved against. */
export interface InputDocument {
	/** The input file's name, e.g. "multi-item-order". */
	name: string;
	/** The text of the input file. */
	text: string;
	/** The value of the input file's "input" property, or undefined when it has none. */
	root: Node | undefined;
}

/** The values that a path selects from an input document. */
export interface PathValues {
	input: InputDocument;
	/** The values found (none when the path is missing), or undefined when they can't be worked out. */
	values: Node[] | undefined;
}

const pathName = /[\p{L}_][\p{L}\p{N}_]*/uy;
const loopKey = /#foreach\s*\(\s*@\w+(?:\s*;\s*@\w+)?\s+in\s+/y;
const loopSourceBefore = /#foreach\s*\(\s*@\w+(?:\s*;\s*@\w+)?\s+in\s+$/;
const missingAllowed = /#(?:exists|isMissing)\b|\?\?|\?->|\?\./;
const wordBefore = /[\w$@.\]]$/;

/**
 * Reads a preview input file, giving the document that transformers are run against (its "input" property).
 */
export function readInputDocument(name: string, text: string): InputDocument {
	const tree = parseTree(text, [], { allowTrailingComma: true });
	const input = tree?.type === 'object'
		? tree.children?.find(x => x.children?.[0]?.value === 'input')?.children?.[1]
		: undefined;

	return { name, text, root: input };
}

/**
 * Finds every JSON Path within a transformer document, in the order that they appear.
 */
export function getAllPathReferences(text: string): PathReference[] {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const references: PathReference[] = [];

	const visit = (node: Node) => {
		if (node.type === 'string') {
			references.push(...findPaths(text, node));
		}

		node.children?.forEach(visit);
	};

	if (root) {
		visit(root);
	}

	return references;
}

/**
 * Finds the JSON Path that spans the given offset of a transformer document, along with the segment under the offset
 * (undefined when it's on the "$" itself).
 */
export function getPathReferenceAt(text: string, offset: number): { path: PathReference; segmentIndex: number | undefined } | undefined {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const node = root && findNodeAtOffset(root, offset, true);

	if (node?.type !== 'string') {
		return undefined;
	}

	const path = findPaths(text, node).find(x => offset >= x.start && offset <= x.end);

	if (!path) {
		return undefined;
	}

	const index = path.segments.findIndex(x => offset >= x.start && offset <= x.end);

	return { path, segmentIndex: index < 0 ? undefined : index };
}

/** Where a property name is being typed after a path, e.g. "$.order.cu" or "$.order.". */
export interface PathCompletionContext {
	/** The path before the name being typed, e.g. "$.order" for "$.order.cu". */
	path: PathReference;
	/** The part of the name typed so far. */
	partialName: string;
	/** The document offset of the "." before the name, which a completion replaces from (with brackets if needed). */
	replaceStart: number;
}

/**
 * Determines whether a property name of a JSON Path is being typed at the given offset of a transformer document,
 * which is right after a "." that follows a path.
 */
export function getPathCompletionContext(text: string, offset: number): PathCompletionContext | undefined {
	const location = getStringLocation(text, offset);

	if (!location) {
		return undefined;
	}

	const typed = location.textBeforeCursor;
	const contentStart = getStringContentStart(location.node);
	let pathStart: number | undefined;

	forEachOutsideLiterals(typed, i => {
		if (isPathStart(typed, i)) {
			pathStart = i;
			// A path ends at what can't be part of it, after which another one may start.
			return parsePath(typed, i).end - 1;
		}
	});

	if (pathStart === undefined) {
		return undefined;
	}

	const parsed = parsePath(typed, pathStart);
	let segments = parsed.segments;
	let partialName: string;
	let dot: number;

	const rest = typed.slice(parsed.end);
	const typing = /^\.([\p{L}\p{N}_]*)$/u.exec(rest);

	if (typing) {
		partialName = typing[1];
		dot = parsed.end;
	} else if (rest === '' && segments.at(-1)?.kind === 'name' && typed[segments.at(-1)!.start - 1] === '.') {
		// The name being typed is read as the path's last segment.
		const last = segments.at(-1) as { name: string; start: number };

		partialName = last.name;
		dot = last.start - 1;
		segments = segments.slice(0, -1);
	} else {
		return undefined;
	}

	if (segments.some(x => x.kind === 'complex')) {
		return undefined;
	}

	const shift = (x: PathSegment): PathSegment => ({ ...x, start: x.start + contentStart, end: x.end + contentStart });
	const path: PathReference = {
		text: typed.slice(pathStart, dot),
		start: contentStart + pathStart,
		end: contentStart + dot,
		segments: segments.map(shift),
		...getPathContext(text, location.node, typed, pathStart)
	};

	return { path, partialName, replaceStart: contentStart + dot };
}

/**
 * Selects the values at a path from each input document, or at its first segments, e.g. 1 for "$.order" from
 * "$.order.items".
 */
export function resolvePath(path: PathReference, inputs: readonly InputDocument[], segmentCount = path.segments.length): PathValues[] {
	const segments = path.segments.slice(0, segmentCount);

	return inputs.map(input => ({ input, values: resolveIn(input, segments, path.isLoopSource, path.loops) }));
}

/**
 * Gets the property names that can follow a path, from the objects that it selects in any input document, in the
 * order that they're first found, along with an example of each one's value.
 */
export function getPropertyCompletions(path: PathReference, inputs: readonly InputDocument[]): { name: string; example: Node; inputs: string[] }[] {
	const found = new Map<string, { name: string; example: Node; inputs: string[] }>();

	for (const input of inputs) {
		// A loop's source may be found in any enclosing loop's elements, or the source document, so all of them are offered.
		const candidates = path.isLoopSource
			? [...path.loops.map((_, i) => loopElements(input, path.loops, i) ?? []), input.root ? [input.root] : []]
				.flatMap(x => select(x, path.segments) ?? [])
			: resolveIn(input, path.segments, false, path.loops) ?? [];

		for (const value of candidates) {
			for (const property of value.type === 'object' ? value.children ?? [] : []) {
				const name = property.children?.[0]?.value;
				const propertyValue = property.children?.[1];

				if (typeof name !== 'string' || !propertyValue) {
					continue;
				}

				const entry = found.get(name) ?? { name, example: propertyValue, inputs: [] };

				if (!entry.inputs.includes(input.name)) {
					entry.inputs.push(input.name);
				}

				found.set(name, entry);
			}
		}
	}

	return [...found.values()];
}

/**
 * Gets how a property name is written after a path: after a dot when it can be, and otherwise in brackets, e.g.
 * ".country" or "['first-name']".
 */
export function formatPathName(name: string): string {
	pathName.lastIndex = 0;

	const match = pathName.exec(name);

	return match?.[0].length === name.length ? `.${name}` : `['${name.replace(/\\/g, '\\\\').replace(/'/g, '\\\'')}']`;
}

/** A path that has no value in any input document. */
export interface MissingPath {
	path: PathReference;
	/** The index of the first segment that no input document has a value for. */
	segmentIndex: number;
	/** The input documents that were checked. */
	inputs: string[];
}

/**
 * Finds the paths of a transformer that select nothing from every input document. Only paths that select one value
 * are checked (a wildcard or filter can rightly select nothing), and not those the expression expects may be missing.
 */
export function getMissingPaths(text: string, inputs: readonly InputDocument[]): MissingPath[] {
	const usable = inputs.filter(x => x.root);

	if (usable.length === 0) {
		return [];
	}

	return getAllPathReferences(text).flatMap(path => {
		if (path.allowsMissing || path.segments.length === 0 || path.segments.some(x => x.kind === 'wildcard' || x.kind === 'complex')) {
			return [];
		}

		const results = resolvePath(path, usable);

		if (results.some(x => x.values === undefined || x.values.length > 0)) {
			return [];
		}

		// Reports the first segment that's missing from all of them, e.g. "country" when $.order is found.
		let segmentIndex = path.segments.length - 1;

		while (segmentIndex > 0 && resolvePath(path, usable, segmentIndex).every(x => x.values?.length === 0)) {
			segmentIndex--;
		}

		return [{ path, segmentIndex, inputs: usable.map(x => x.name) }];
	});
}

/** The most lines of a value to show (e.g. on hover), after which it's cut off. */
const maxValueLines = 20;

/**
 * Formats a value from an input document as JSON, as written for a single value and indented for an object or array,
 * cut off when it's long.
 */
export function formatValue(input: InputDocument, value: Node): string {
	const text = value.type === 'object' || value.type === 'array'
		? JSON.stringify(getNodeValue(value), undefined, 2)
		// Shows a number as written, which may have more precision than a JavaScript number.
		: input.text.substr(value.offset, value.length);

	const lines = text.split('\n');

	return lines.length > maxValueLines ? [...lines.slice(0, maxValueLines), '  …'].join('\n') : text;
}

/** Describes a value briefly, e.g. "string", "object with 3 properties" or "array of 2". */
export function describeValue(value: Node): string {
	switch (value.type) {
		case 'object':
			return `object with ${count(value.children?.length ?? 0, 'property', 'properties')}`;
		case 'array':
			return `array of ${value.children?.length ?? 0}`;
		default:
			return value.type;
	}
}

function count(value: number, singular: string, plural: string): string {
	return `${value} ${value === 1 ? singular : plural}`;
}

function resolveIn(input: InputDocument, segments: PathSegment[], isLoopSource: boolean, loops: readonly (PathSegment[] | undefined)[]): Node[] | undefined {
	if (!input.root) {
		return undefined;
	}

	if (isLoopSource) {
		// Looked for in the closest loop's elements first, then outward to the source document.
		for (let i = loops.length - 1; i >= 0; i--) {
			const elements = loopElements(input, loops, i);
			const found = elements && select(elements, segments);

			if (!found) {
				return undefined;
			}

			if (found.length > 0) {
				return found;
			}
		}
	}

	return select([input.root], segments);
}

/**
 * Gets the elements (or property values) that the given loop goes through, across every element of its enclosing
 * loops, or undefined when they can't be worked out.
 */
function loopElements(input: InputDocument, loops: readonly (PathSegment[] | undefined)[], index: number): Node[] | undefined {
	const source = loops[index];
	const sources = source && resolveIn(input, source, true, loops.slice(0, index));

	return sources?.flatMap(x => x.type === 'array'
		? x.children ?? []
		: x.type === 'object' ? (x.children ?? []).flatMap(p => p.children?.[1] ?? []) : []);
}

function select(from: Node[], segments: readonly PathSegment[]): Node[] | undefined {
	let current = from;

	for (const segment of segments) {
		const next: Node[] = [];

		for (const value of current) {
			switch (segment.kind) {
				case 'name': {
					// With a duplicate property name, the last one is the one that's read.
					const property = value.type === 'object'
						? value.children?.filter(x => x.children?.[0]?.value === segment.name).at(-1)
						: undefined;

					next.push(...property?.children?.[1] ? [property.children[1]] : []);
					break;
				}
				case 'index': {
					const elements = value.type === 'array' ? value.children ?? [] : [];
					const element = elements[segment.index < 0 ? elements.length + segment.index : segment.index];

					next.push(...element ? [element] : []);
					break;
				}
				case 'wildcard':
					next.push(...value.type === 'array'
						? value.children ?? []
						: value.type === 'object' ? (value.children ?? []).flatMap(p => p.children?.[1] ?? []) : []);
					break;
				case 'complex':
					return undefined;
			}
		}

		current = next;
	}

	return current;
}

/**
 * Finds the paths in a JSON string of a transformer, outside of its string literals.
 */
function findPaths(text: string, node: Node): PathReference[] {
	const content = getStringContent(text, node);
	const contentStart = getStringContentStart(node);
	const paths: PathReference[] = [];

	forEachOutsideLiterals(content, i => {
		if (!isPathStart(content, i)) {
			return;
		}

		const parsed = parsePath(content, i);
		const shift = (x: PathSegment): PathSegment => ({ ...x, start: x.start + contentStart, end: x.end + contentStart });

		paths.push({
			text: content.slice(i, parsed.end),
			start: contentStart + i,
			end: contentStart + parsed.end,
			segments: parsed.segments.map(shift),
			...getPathContext(text, node, content, i)
		});

		return parsed.end - 1;
	});

	return paths;
}

/** Whether a "$" starts a path, rather than being part of a word (e.g. "US$"). */
function isPathStart(expression: string, index: number): boolean {
	return expression[index] === '$' && !wordBefore.test(expression.slice(0, index));
}

/**
 * Works out where a path sits: within which loops, whether it's a loop's source, and whether its expression allows it
 * to be missing.
 */
function getPathContext(text: string, node: Node, content: string, pathStart: number): Pick<PathReference, 'isLoopSource' | 'loops' | 'allowsMissing'> {
	return {
		isLoopSource: isPropertyName(node) && loopSourceBefore.test(content.slice(0, pathStart)),
		loops: getEnclosingLoops(text, node),
		allowsMissing: allowsMissing(content)
	};
}

/**
 * Whether an expression expects that its paths may be missing. This is decided for the whole expression, as it's
 * enough to keep from reporting paths that are rightly missing, e.g. "#valueOf($.a) ?? 'none'".
 */
function allowsMissing(expression: string): boolean {
	let outsideLiterals = '';

	forEachOutsideLiterals(expression, i => {
		outsideLiterals += expression[i];
	});

	return missingAllowed.test(outsideLiterals);
}

/**
 * Gets the sources of the #foreach loops whose templates contain the given node, outermost first.
 */
function getEnclosingLoops(text: string, node: Node): (PathSegment[] | undefined)[] {
	const loops: (PathSegment[] | undefined)[] = [];

	for (let child = node, parent = node.parent; parent; child = parent, parent = parent.parent) {
		const key = parent.type === 'property' ? parent.children?.[0] : undefined;

		// Only the property's value is the loop's template: its name is where the loop is declared.
		if (!key || parent.children?.[1] !== child || key.type !== 'string') {
			continue;
		}

		const content = getStringContent(text, key);

		// The key starts with the loop, after any whitespace.
		loopKey.lastIndex = content.length - content.trimStart().length;

		if (!loopKey.test(content)) {
			continue;
		}

		const sourceStart = loopKey.lastIndex;

		loops.unshift(isPathStart(content, sourceStart) ? parsePath(content, sourceStart).segments : undefined);
	}

	return loops;
}

/**
 * Reads a path starting at the "$" at the given index of an expression, up to the first character that can't be part
 * of it. The offsets of the segments are within the expression.
 */
function parsePath(expression: string, start: number): { segments: PathSegment[]; end: number } {
	const segments: PathSegment[] = [];
	let i = start + 1;

	for (;;) {
		if (expression[i] === '.') {
			if (expression[i + 1] === '.') {
				// Recursive descent, e.g. $..sku or $..*, which can select from anywhere below.
				const after = readAfterDot(expression, i + 2);

				segments.push({ kind: 'complex', start: i, end: after ?? i + 2 });
				i = after ?? i + 2;
				continue;
			}

			if (expression[i + 1] === '*') {
				segments.push({ kind: 'wildcard', start: i + 1, end: i + 2 });
				i += 2;
				continue;
			}

			pathName.lastIndex = i + 1;

			const name = pathName.exec(expression);

			if (!name) {
				break;
			}

			segments.push({ kind: 'name', name: name[0], start: i + 1, end: i + 1 + name[0].length });
			i += 1 + name[0].length;
		} else if (expression[i] === '[') {
			const close = findClosingBracket(expression, i);

			if (close === undefined) {
				break;
			}

			segments.push(readBracket(expression.slice(i + 1, close), i, close + 1));
			i = close + 1;
		} else {
			break;
		}
	}

	return { segments, end: i };
}

function readAfterDot(expression: string, index: number): number | undefined {
	if (expression[index] === '*') {
		return index + 1;
	}

	if (expression[index] === '[') {
		const close = findClosingBracket(expression, index);

		return close === undefined ? undefined : close + 1;
	}

	pathName.lastIndex = index;

	const name = pathName.exec(expression);

	return name ? index + name[0].length : undefined;
}

function readBracket(inner: string, start: number, end: number): PathSegment {
	const trimmed = inner.trim();
	const quoted = /^'((?:[^'\\]|\\.)*)'$/.exec(trimmed);

	if (quoted) {
		return { kind: 'name', name: quoted[1].replace(/\\(.)/g, '$1'), start, end };
	}

	if (/^-?\d+$/.test(trimmed)) {
		return { kind: 'index', index: Number(trimmed), start, end };
	}

	return trimmed === '*' ? { kind: 'wildcard', start, end } : { kind: 'complex', start, end };
}

/**
 * Finds the "]" that closes the "[" at the given index, skipping over quoted names and nested brackets (e.g. within a
 * filter), or undefined when there isn't one.
 */
function findClosingBracket(expression: string, open: number): number | undefined {
	let depth = 0;
	let quote: string | undefined;

	for (let i = open; i < expression.length; i++) {
		const current = expression[i];

		if (quote) {
			if (current === '\\') {
				i++;
			} else if (current === quote) {
				quote = undefined;
			}
		} else if (current === '\'') {
			quote = current;
		} else if (current === '[') {
			depth++;
		} else if (current === ']' && --depth === 0) {
			return i;
		}
	}

	return undefined;
}
