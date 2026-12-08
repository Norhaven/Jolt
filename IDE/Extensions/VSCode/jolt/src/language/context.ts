import { Node, findNodeAtOffset, parseTree } from 'jsonc-parser';
import { MethodTarget } from './library';

export interface ExpressionContext {
	/** Where the expression sits in the transformer, which determines the library methods that are valid there. */
	target: MethodTarget;
	/** The raw text of the enclosing JSON string, from just after its opening quote up to the cursor. */
	textBeforeCursor: string;
}

export interface StringLocation {
	/** The JSON string node (a property name or a string value) that contains the cursor. */
	node: Node;
	/** The raw text of the string, from just after its opening quote up to the cursor. */
	textBeforeCursor: string;
}

const unescapedQuote = /(^|[^\\])(\\\\)*"/;

/**
 * Finds the JSON string that contains the given offset of a transformer document, or undefined when the offset is
 * not inside a JSON string (Jolt expressions only ever appear within property names and string values).
 */
export function getStringLocation(text: string, offset: number): StringLocation | undefined {
	const root = parseTree(text);

	if (!root) {
		return undefined;
	}

	const node = findNodeAtOffset(root, offset, true);

	if (!node || node.type !== 'string' || offset <= node.offset) {
		return undefined;
	}

	const textBeforeCursor = text.slice(node.offset + 1, offset);

	// Guards against the cursor sitting just after the closing quote, which is still within the node's bounds.
	if (unescapedQuote.test(textBeforeCursor)) {
		return undefined;
	}

	return { node, textBeforeCursor };
}

/**
 * Determines the Jolt expression context at the given offset of a transformer document, or undefined when the
 * offset is not inside a JSON string.
 */
export function getExpressionContext(text: string, offset: number): ExpressionContext | undefined {
	const location = getStringLocation(text, offset);

	if (!location) {
		return undefined;
	}

	return { target: getTarget(location.node, location.textBeforeCursor), textBeforeCursor: location.textBeforeCursor };
}

/** The offset of a JSON string's text, just after its opening quote. */
export function getStringContentStart(node: Node): number {
	return node.offset + 1;
}

/** The raw text of a JSON string, without its quotes (an unterminated string has no closing quote to remove). */
export function getStringContent(text: string, node: Node): string {
	const end = node.offset + node.length;
	const isTerminated = node.length >= 2 && text[end - 1] === '"';

	return text.slice(getStringContentStart(node), isTerminated ? end - 1 : end);
}

const jsonEscapes: Record<string, string> = { '"': '"', '\\': '\\', '/': '/', b: '\b', f: '\f', n: '\n', r: '\r', t: '\t' };

/**
 * Calls back with the index of each character of an expression that is outside of its string literals ('...').
 * The callback may return the index of the last character it has read (e.g. the end of a token) to continue after it.
 *
 * The expression is the raw text of a JSON string, so JSON escape sequences (e.g. \\ or \") are read as the single
 * character that Jolt sees. Characters written as escape sequences are not passed to the callback, as Jolt's syntax
 * never needs them.
 *
 * Within a literal, a quote or a brace of text is written as two of them ('it''s' or '\d{{3}}'), and a backslash is
 * text like any other character. An expression interpolated in a literal, between a single '{' and its '}' (e.g. the
 * @x.name of 'Hi {@x.name}'), is outside of it, so its characters are passed to the callback, though the braces around
 * it aren't.
 *
 * A regex literal (e.g. /^\d{3}$/i) is skipped as a whole too, as Jolt reads it: a '/' straight after a '(', ',', '['
 * or ':' starts one, which runs to the next '/' that isn't escaped with a backslash or within a character class (e.g. [/]),
 * followed by its flags.
 */
// The characters that a '/' starts a regex literal straight after, where it can't be a division.
const regexLiteralStartsAfter = new Set(['(', ',', '[', ':']);

export function forEachOutsideLiterals(expression: string, callback: (index: number) => number | void): void {
	// What the characters are within: a literal, or an expression (the whole one, or one interpolated in a literal),
	// with how many of the braces of its own object literals are open, so that its closing '}' can be told from theirs.
	const within: { isLiteral: boolean; openBraces: number }[] = [{ isLiteral: false, openBraces: 0 }];

	// The character before the current one that isn't whitespace, which tells a regex literal's '/' from a division.
	let previous = '';

	for (let i = 0; i < expression.length;) {
		const length = jsonCharacterLength(expression, i);
		const current = length === 1 ? expression[i] : decodeJsonEscape(expression.substr(i, length));
		const innermost = within[within.length - 1];

		if (!innermost.isLiteral && current === '/' && regexLiteralStartsAfter.has(previous)) {
			i = endOfRegexLiteral(expression, i + length);
			previous = '/';
			continue;
		}

		if (!/\s/.test(current)) {
			previous = current;
		}

		if (innermost.isLiteral) {
			// Quotes and braces can't be written as JSON escape sequences, so a doubled one is two characters in a row.
			if ((current === '\'' || current === '{' || current === '}') && expression[i + 1] === current) {
				i += 2;
				continue;
			}

			if (current === '\'') {
				within.pop();
			} else if (current === '{') {
				within.push({ isLiteral: false, openBraces: 0 });
			}
		} else if (current === '\'') {
			within.push({ isLiteral: true, openBraces: 0 });
		} else if (current === '}' && within.length > 1 && innermost.openBraces === 0) {
			within.pop();
		} else if (length === 1) {
			if (current === '{') {
				innermost.openBraces++;
			} else if (current === '}' && innermost.openBraces > 0) {
				innermost.openBraces--;
			}

			const last = callback(i);

			if (last !== undefined) {
				i = last + 1;
				continue;
			}
		}

		i += length;
	}
}

/** The number of characters of raw JSON string text that the character at the given index takes (e.g. 2 for \"). */
function jsonCharacterLength(expression: string, index: number): number {
	return expression[index] !== '\\' ? 1 : expression[index + 1] === 'u' ? 6 : 2;
}

/**
 * Finds where a regex literal ends, given the index just after its opening '/': just past its closing '/' and any
 * flags, or the end of the expression when it has no closing '/'. A backslash escapes the character after it, and a
 * '/' within a character class is part of it, as is a ']' straight after the class's '[' or '[^' (e.g. []a]).
 */
function endOfRegexLiteral(expression: string, start: number): number {
	// The number of characters read within the character class that the pattern is in, if it's in one, not counting a
	// '^' straight after its '['.
	let classRead: number | undefined;
	let isClassNegated = false;

	for (let i = start; i < expression.length;) {
		const length = jsonCharacterLength(expression, i);
		const current = length === 1 ? expression[i] : decodeJsonEscape(expression.substr(i, length));

		i += length;

		if (current === '\\') {
			i += i < expression.length ? jsonCharacterLength(expression, i) : 0;

			if (classRead !== undefined) {
				classRead++;
			}
		} else if (classRead !== undefined) {
			if (current === '^' && classRead === 0 && !isClassNegated) {
				isClassNegated = true;
			} else if (current === ']' && classRead > 0) {
				classRead = undefined;
			} else {
				classRead++;
			}
		} else if (current === '[') {
			classRead = 0;
			isClassNegated = false;
		} else if (current === '/') {
			while (i < expression.length && /[A-Za-z0-9]/.test(expression[i])) {
				i++;
			}

			return i;
		}
	}

	return expression.length;
}

function decodeJsonEscape(sequence: string): string {
	if (sequence[1] === 'u') {
		const code = parseInt(sequence.substring(2), 16);

		return Number.isNaN(code) ? '�' : String.fromCharCode(code);
	}

	// An invalid escape is reported by validation, so it is read leniently as the character after the backslash.
	return jsonEscapes[sequence[1]] ?? sequence[1] ?? '';
}

/**
 * Whether the given string node is a property name rather than a value.
 */
export function isPropertyName(node: Node): boolean {
	return node.parent?.type === 'property' && node.parent.children?.[0] === node;
}

/**
 * Whether the given property is a case within a #match case list (i.e. a single-property object in its array).
 */
export function isMatchCase(property: Node): boolean {
	const caseList = property.parent?.parent;

	return caseList?.type === 'array' && isValueOfKey(caseList, /^#match\s*\(/);
}

function getTarget(node: Node, textBeforeCursor: string): MethodTarget {
	const parent = node.parent;

	if (parent?.type === 'array' && isValueOfKey(parent, /^#using\s*\(/) && isStatementPosition(textBeforeCursor)) {
		return 'statementBlock';
	}

	// Arguments to a method call are always value expressions, regardless of where the call itself sits.
	if (isWithinCallArguments(textBeforeCursor)) {
		return 'propertyValue';
	}

	if (parent && isPropertyName(node)) {
		// The keys of the single-property objects in a #match case list are match arms (#is, #given, #default).
		return isMatchCase(parent) ? 'matchBlock' : 'propertyName';
	}

	return 'propertyValue';
}

/**
 * Whether an entry of a #using array is at a place that takes a statement: its root, the parameters of #when after
 * its condition, and within parentheses around either of those. Statements can't be piped into.
 */
function isStatementPosition(expression: string): boolean {
	const groups: { isTransparent: boolean; isWhen: boolean; parameter: number }[] = [];

	forEachOutsideLiterals(expression, i => {
		const current = expression[i];

		if (current === '(') {
			const name = /#([\w.]+)\s*$/.exec(expression.slice(0, i))?.[1];

			groups.push({ isTransparent: !name, isWhen: name === 'when', parameter: 0 });
		} else if (current === '[' || current === '{') {
			groups.push({ isTransparent: false, isWhen: false, parameter: 0 });
		} else if (current === ')' || current === ']' || current === '}') {
			groups.pop();
		} else if (current === ',' && groups.length > 0) {
			groups[groups.length - 1].parameter++;
		}
	});

	return !/->\s*#?[\w.]*$/.test(expression) && groups.every(x => x.isTransparent || (x.isWhen && x.parameter > 0));
}

function isValueOfKey(node: Node, keyPattern: RegExp): boolean {
	const property = node.parent;

	if (property?.type !== 'property' || property.children?.[1] !== node) {
		return false;
	}

	return keyPattern.test(String(property.children[0].value).trim());
}

function isWithinCallArguments(expression: string): boolean {
	let depth = 0;

	forEachOutsideLiterals(expression, i => {
		if (expression[i] === '(') {
			depth++;
		} else if (expression[i] === ')' && depth > 0) {
			depth--;
		}
	});

	return depth > 0;
}
