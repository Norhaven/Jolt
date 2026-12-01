import { findNodeAtOffset, Node, parseTree } from 'jsonc-parser';
import { getExpressionContext, getStringContent, isMatchCase, isPropertyName } from './context';
import { getDeclarationInsertion } from './quickFixes';
import { getAllVariableReferences, getVariableOccurrences, getVariableReferenceAt, resolveVariableAt, Span, VariableBinding } from './variables';

/** A change to a transformer document: the text that replaces the given number of characters at an offset. */
export interface TextEdit {
	offset: number;
	length: number;
	text: string;
}

/** A refactoring that can be applied, or why it can't be (shown when refactorings are asked for). */
export type Refactoring =
	| { title: string; edits: TextEdit[]; disabled?: undefined }
	| { title: string; disabled: string; edits?: undefined };

/** An extracted variable, along with where its first reference ends up, so that it can be renamed straight away. */
export type Extraction = Refactoring & { name?: string; referenceOffset?: number };

/**
 * The expression in a JSON string of a transformer, as the Jolt library's tokenizer read it (the language server's
 * "jolt/expressionTokens" request). All offsets are document offsets, with ends exclusive.
 */
export interface JoltExpression {
	/** Where the string's text starts, just after its opening quote. */
	start: number;
	/** Where the string's text ends, at its closing quote. */
	end: number;
	isPropertyName: boolean;
	/** Whether Jolt reads the string as an expression, rather than as literal text. */
	isExpression: boolean;
	tokens: JoltToken[];
	/** Why the rest of the expression couldn't be read, after the tokens before the problem. */
	error?: { message: string; offset: number };
}

export interface JoltToken {
	/** The name of Jolt's ExpressionTokenCategory, e.g. "StartOfMethodCall". */
	category: string;
	start: number;
	end: number;
}

/** Gets the expression in the JSON string that contains a document offset, as Jolt read it. */
export type ExpressionReader = (offset: number) => JoltExpression | undefined;

type TokenKind =
	| 'literal' | 'number' | 'path' | 'var' | 'step' | 'name' | 'hash' | 'open' | 'close' | 'comma' | 'colon'
	| 'operator' | 'not' | 'pipe' | 'keyword' | 'range' | 'other';

interface Token {
	kind: TokenKind;
	/** The document offset where the token starts. */
	start: number;
	end: number;
	/** How many groups ((...), [...], or {...}) the token is within. Brackets are at the depth of their group's outside. */
	depth: number;
	text: string;
}

/** The kind of token that each of Jolt's token categories is, for those that aren't converted specially. */
const kinds: Record<string, TokenKind> = {
	StartOfMethodCall: 'hash',
	Identifier: 'name',
	StartOfMethodParameters: 'open',
	OpenParenthesesGroup: 'open',
	StartOfIndexerOrArrayLiteral: 'open',
	StartOfObjectLiteral: 'open',
	StartOfInterpolatedString: 'open',
	StartOfInterpolation: 'open',
	CloseParenthesesGroup: 'close',
	EndOfIndexerOrArrayLiteral: 'close',
	EndOfObjectLiteral: 'close',
	EndOfInterpolatedString: 'close',
	EndOfInterpolation: 'close',
	ParameterSeparator: 'comma',
	LambdaSeparatorOrObjectLiteralPropertySeparator: 'colon',
	StringLiteral: 'literal',
	InterpolatedStringText: 'literal',
	BooleanLiteral: 'literal',
	NullLiteral: 'literal',
	TypeLiteral: 'literal',
	GeneratedNameIdentifier: 'literal',
	NumericLiteral: 'number',
	PathLiteral: 'path',
	RangeVariable: 'var',
	NullSafeRangeVariableDereference: 'var',
	PropertyDereference: 'step',
	NullSafePropertyDereference: 'step',
	LogicalNot: 'not',
	In: 'keyword',
	As: 'keyword',
	Into: 'keyword',
	RangeExpression: 'range',
	RangeExpressionOperator: 'range',
	RangeEndIndexer: 'range',
	IndexFromEndOperator: 'range'
};

/** Binary operators, by how tightly they bind (higher binds tighter), as in Jolt's operator precedence table. */
const precedence: Record<string, number> = {
	'??': 0, '||': 1, '&&': 2, '==': 3, '!=': 3, '<': 4, '>': 4, '<=': 4, '>=': 4, '+': 5, '-': 5, '*': 6, '/': 6, '%': 6
};
const operatorCategories = new Set([
	'NullCoalescing', 'LogicalOr', 'LogicalAnd', 'EqualComparison', 'NotEqualComparison', 'LessThanComparison', 'GreaterThanComparison',
	'LessThanOrEqualComparison', 'GreaterThanOrEqualComparison', 'Addition', 'Subtraction', 'Multiplication', 'Division', 'Modulo'
]);
/** Operators whose right side is only evaluated when needed, so moving it elsewhere would always evaluate it. */
const shortCircuiting = new Set(['??', '||', '&&']);
const lambdaStart = /^@\w+(?:\s*;\s*@\w+)*\s*:/;
/** The kinds of token after which a "-" before a number makes it negative, rather than subtracting it. */
const beforeNegative = /^(operator|not|open|comma|colon|keyword)$/;

/**
 * Gets the document offsets of the JSON strings that the refactorings at the given selection need to read: the one at
 * the selection, and for a variable there, each string that uses it and the string that declares its value.
 */
export function getRefactoringOffsets(text: string, selection: Span): number[] {
	const offsets = [selection.start];
	const binding = getVariableReferenceAt(text, selection.start)?.binding;

	if (binding?.kind === 'declared' && binding.declaration) {
		offsets.push(...getVariableOccurrences(text, binding).map(x => x.start));

		const root = parseTree(text, [], { allowTrailingComma: true });
		const value = root && findNodeAtOffset(root, binding.declaration.start, true)?.parent?.children?.[1];

		if (value?.type === 'string') {
			offsets.push(value.offset + 1);
		}
	}

	return [...new Set(offsets)];
}

/** Creates a reader of the expressions that the language server read at the given offsets. */
export function createExpressionReader(results: readonly (JoltExpression | null | undefined)[]): ExpressionReader {
	const expressions = results.filter((x): x is JoltExpression => x !== null && x !== undefined);

	return offset => expressions.find(x => offset >= x.start && offset <= x.end);
}

/**
 * Converts the tokens that Jolt read into the tokens that the refactorings work with. Jolt reads a pipe and its "#" as
 * one token, which becomes two here, and a "-" written before a number (e.g. "-1") becomes part of it.
 */
function toTokens(text: string, expression: JoltExpression): Token[] {
	const tokens: Token[] = [];
	let depth = 0;
	const push = (kind: TokenKind, start: number, end: number) => tokens.push({ kind, start, end, depth, text: text.slice(start, end).trim() });

	// Copied, as a negative number's start is moved to its "-".
	const source = expression.tokens.map(x => ({ ...x }));

	for (const [index, token] of source.entries()) {
		const previous = tokens[tokens.length - 1];
		const next = source[index + 1];

		if (token.category === 'StartOfPipedMethodCall' || token.category === 'StartOfNullConditionalPipedMethodCall') {
			// The token covers the pipe and the "#" after it (e.g. "?->#").
			push('pipe', token.start, token.end - 1);
			push('hash', token.end - 1, token.end);
		} else if (token.category === 'Subtraction' && next?.category === 'NumericLiteral' && next.start === token.end
			&& (!previous || beforeNegative.test(previous.kind))) {
			// Read with the number that follows it, as a single negative number.
			next.start = token.start;
		} else if (operatorCategories.has(token.category)) {
			push('operator', token.start, token.end);
		} else {
			const kind = kinds[token.category] ?? 'other';

			if (kind === 'close') {
				depth = Math.max(0, depth - 1);
			}

			push(kind, token.start, token.end);

			if (kind === 'open') {
				depth++;
			}
		}
	}

	return tokens;
}

/** The index of the token that closes the group opened by the given token, or -1 when it isn't closed. */
function findClose(tokens: Token[], openIndex: number): number {
	const depth = tokens[openIndex].depth;

	for (let i = openIndex + 1; i < tokens.length; i++) {
		if (tokens[i].kind === 'close' && tokens[i].depth === depth) {
			return i;
		}
	}

	return -1;
}

/** Whether a span of tokens is a single operand that can start a pipe chain, and can be piped without changing it. */
function isPipeSource(tokens: Token[], depth: number): boolean {
	const top = tokens.filter(x => x.depth === depth);
	const first = top[0];

	if (!first || !(first.kind === 'hash' || first.kind === 'var' || first.kind === 'open')) {
		return false;
	}

	// A null-conditional step or pipe skips the rest of its chain, so piping on from it would skip the new call too.
	return top.every(x => !/^(operator|not|keyword|comma|colon|literal|number|path)$/.test(x.kind)
		&& !(x.kind === 'pipe' && x.text === '?->')
		&& !(x.kind === 'step' && x.text.startsWith('?')));
}

/** A method call in an expression: its name, the "#" before it, and the pipe that it's the target of. */
interface Call {
	name: Token;
	pipe?: Token;
	open: number;
	close: number;
	/** The index of the call's "#". */
	first: number;
}

function findCallAt(tokens: Token[], offset: number): Call | undefined {
	for (let i = 1; i < tokens.length; i++) {
		const name = tokens[i];

		if (name.kind !== 'name' || tokens[i - 1].kind !== 'hash' || tokens[i + 1]?.kind !== 'open' || tokens[i + 1].text !== '(') {
			continue;
		}

		const pipe = tokens[i - 2]?.kind === 'pipe' ? tokens[i - 2] : undefined;

		if (offset >= (pipe ?? tokens[i - 1]).start && offset <= name.end) {
			const close = findClose(tokens, i + 1);

			return close < 0 ? undefined : { name, pipe, open: i + 1, close, first: i - 1 };
		}
	}

	return undefined;
}

/** The expression in the JSON string at an offset, with its tokens, when Jolt could read all of it. */
function readExpression(text: string, offset: number, read: ExpressionReader): { expression: JoltExpression; tokens: Token[] } | undefined {
	const expression = read(offset);

	return expression && !expression.error ? { expression, tokens: toTokens(text, expression) } : undefined;
}

/**
 * Gets the refactorings that convert the method call at the given offset (on its name or its "#") between a nested
 * call and a pipe: #a(#b(x), y) becomes #b(x)->#a(y), and #b(x)->#a(y) becomes #a(#b(x), y). A pipe passes the value
 * before it as the first argument of the call after it.
 */
export function getPipeRefactorings(text: string, offset: number, read: ExpressionReader): Refactoring[] {
	const found = readExpression(text, offset, read);

	if (!found || (!found.expression.isPropertyName && !found.expression.isExpression)) {
		return [];
	}

	const { expression, tokens } = found;
	const call = findCallAt(tokens, offset);

	if (!call) {
		return [];
	}

	const name = call.name.text;
	const edit = (from: number, to: number, replacement: string): TextEdit[] => [{ offset: from, length: to - from, text: replacement }];

	if (call.pipe) {
		const title = `Convert to nested call of '#${name}'`;

		if (call.pipe.text === '?->') {
			return [{ title, disabled: 'A null-conditional pipe (?->) skips the call when the value is null, which a nested call can\'t do.' }];
		}

		const pipeIndex = tokens.indexOf(call.pipe);
		const depth = call.pipe.depth;
		let first = pipeIndex;

		// The piped value runs back to the start of its operand: the start of the group, or an operator or separator.
		while (first > 0) {
			const previous = tokens[first - 1];

			if (previous.depth < depth || (previous.depth === depth && /^(operator|not|comma|colon|keyword)$/.test(previous.kind))) {
				break;
			}

			first--;
		}

		if (first === pipeIndex || (expression.isPropertyName && depth === 0)) {
			return [];
		}

		const source = tokens.slice(first, pipeIndex);

		if (source.some(x => x.depth === depth && ((x.kind === 'pipe' && x.text === '?->') || (x.kind === 'step' && x.text.startsWith('?')) || isNullSafeVariable(expression, x)))) {
			return [{ title, disabled: 'The piped value is null-conditional (?. or ?->), which skips the rest of its chain when it\'s null, so a nested call would be called when it isn\'t now.' }];
		}

		let sourceText = text.slice(source[0].start, source[source.length - 1].end);
		const isGroup = source[0].kind === 'open' && source[0].text === '(' && findClose(tokens, first) === pipeIndex - 1;

		// Parentheses aren't needed around an argument.
		if (isGroup) {
			sourceText = text.slice(source[0].end, source[source.length - 1].start).trim();
		}

		const argumentsText = text.slice(tokens[call.open].end, tokens[call.close].start).trim();
		const replacement = `#${name}(${sourceText}${argumentsText ? `, ${argumentsText}` : ''})`;

		return [{ title, edits: edit(source[0].start, tokens[call.close].end, replacement) }];
	}

	const title = `Convert to pipe into '#${name}'`;
	const depth = tokens[call.open].depth;

	if (expression.isPropertyName && depth === 0) {
		return [];
	}

	// Statements (e.g. #setAt in a #using block) can't be piped into.
	if (getExpressionContext(text, call.name.start)?.target === 'statementBlock') {
		return [];
	}

	const firstArgumentEnd = tokens.findIndex((x, i) => i > call.open && x.depth === depth + 1 && x.kind === 'comma');
	const argumentEnd = firstArgumentEnd < 0 || firstArgumentEnd > call.close ? call.close : firstArgumentEnd;
	const argument = tokens.slice(call.open + 1, argumentEnd);

	if (argument.length === 0) {
		return [{ title, disabled: `'#${name}' has no arguments to pipe into it.` }];
	}

	const argumentText = text.slice(argument[0].start, argument[argument.length - 1].end);
	const topLevel = argument.filter(x => x.depth === depth + 1);

	if (lambdaStart.test(argumentText) || topLevel.some(x => x.kind === 'colon')) {
		return [{ title, disabled: 'A lambda can\'t be piped.' }];
	}

	if (topLevel.some(x => x.kind === 'range')) {
		return [{ title, disabled: 'A range can\'t be piped.' }];
	}

	// A JSON Path can't start a pipe chain, so it's read with #valueOf, and anything else that can't is put in
	// parentheses, as is a variable that is null-safe, which would skip the call too.
	const source = argument.length === 1 && argument[0].kind === 'path'
		? `#valueOf(${argumentText})`
		: isPipeSource(argument, depth + 1) && !argument.some(x => isNullSafeVariable(expression, x)) ? argumentText : `(${argumentText})`;
	const rest = argumentEnd === call.close ? '' : text.slice(tokens[argumentEnd].end, tokens[call.close].start).trim();

	return [{ title, edits: edit(tokens[call.first].start, tokens[call.close].end, `${source}->#${name}(${rest})`) }];
}

/**
 * Gets the refactoring that extracts the selected expression into a variable declared just before the property that
 * contains it, replacing the selection with a reference to it. Returns undefined when the selection isn't within a
 * single expression, or the reason when it can't be extracted.
 */
export function getExtractVariable(text: string, selection: Span, read: ExpressionReader): Extraction | undefined {
	const found = readExpression(text, selection.start, read);
	const title = 'Extract to variable';

	if (!found || found.expression.isPropertyName || !found.expression.isExpression || selection.end > found.expression.end || selection.end <= selection.start) {
		return undefined;
	}

	const { expression, tokens } = found;

	// Statements (e.g. #setAt in a #using block) aren't values, though their arguments are.
	if (getExpressionContext(text, expression.start)?.target === 'statementBlock' && !tokens.some(x => x.kind === 'open' && x.start < selection.start)) {
		return undefined;
	}

	const first = tokens.findIndex(x => x.end > selection.start);
	const lastExclusive = tokens.findIndex(x => x.start >= selection.end);
	const last = (lastExclusive < 0 ? tokens.length : lastExclusive) - 1;

	if (first < 0 || last < first) {
		return undefined;
	}

	// The selection must be whole tokens, apart from the whitespace around them.
	const selected = tokens.slice(first, last + 1);
	const lastToken = selected[selected.length - 1];
	const isAligned = selected[0].start >= selection.start && lastToken.end <= selection.end
		&& text.slice(selection.start, selected[0].start).trim() === '' && text.slice(lastToken.end, selection.end).trim() === '';

	if (!isAligned) {
		return undefined;
	}

	const depth = selected[0].depth;

	if (lastToken.depth !== depth || selected.some(x => x.depth < depth)) {
		return undefined;
	}

	const top = selected.filter(x => x.depth === depth);
	const before = tokens[first - 1];
	const after = tokens[last + 1];

	// Only a whole operand can be extracted: not part of a method call, a pipe, or a list of arguments.
	if (top.some(x => /^(comma|colon|keyword)$/.test(x.kind))
		|| /^(pipe|step|close|operator)$/.test(selected[0].kind)
		|| /^(pipe|hash|open|operator|not)$/.test(lastToken.kind)
		|| (before && /^(hash|pipe|name|step)$/.test(before.kind))
		|| (after?.kind === 'open' && after.text === '(' && lastToken.kind === 'name')
		|| (selected[0].kind === 'var' && lambdaStart.test(text.slice(selected[0].start, expression.end)))) {
		return undefined;
	}

	// The selection must bind as it does now once it's a single variable.
	const operators = top.filter(x => x.kind === 'operator');
	const lowest = Math.min(...operators.map(x => precedence[x.text] ?? 7));
	const hasOperators = operators.length > 0 || top.some(x => x.kind === 'not');
	const beforeOperator = before && before.depth === depth ? before : undefined;
	const afterOperator = after && after.depth === depth ? after : undefined;

	if (hasOperators && (
		(beforeOperator?.kind === 'operator' && lowest <= (precedence[beforeOperator.text] ?? 7))
		|| beforeOperator?.kind === 'not'
		|| (afterOperator?.kind === 'operator' && lowest < (precedence[afterOperator.text] ?? 7))
		|| (afterOperator && /^(pipe|step)$/.test(afterOperator.kind))
		|| (afterOperator?.kind === 'open' && afterOperator.text === '['))) {
		return { title, disabled: 'The selection is only part of an expression, given the operators around it. Select the whole expression, or add parentheses around the part to extract.' };
	}

	// The right side of ??, && and || is only evaluated when needed, but a variable always is.
	const group = tokens.slice(0, first).filter(x => x.depth === depth);
	const segmentStart = group.map(x => x.kind).lastIndexOf('comma');

	if (group.slice(segmentStart + 1).some(x => x.kind === 'operator' && shortCircuiting.has(x.text))) {
		return { title, disabled: 'The selection follows ??, && or ||, so it\'s only evaluated when needed, and a variable would always evaluate it.' };
	}

	const selectedText = text.slice(selected[0].start, lastToken.end);
	const property = getEnclosingProperty(text, selection.start);

	if (!property) {
		return undefined;
	}

	// The variables that the selection uses must be the same ones just before the property, where it's declared.
	const declaredAt = property.children![0].offset + 1;

	for (const reference of getAllVariableReferences(text)) {
		if (reference.span.start < selection.start || reference.span.end > selection.end || isDeclaredWithin(reference.binding, selection)) {
			continue;
		}

		if (!sameBinding(resolveVariableAt(text, declaredAt, reference.name), reference.binding)) {
			return { title, disabled: `'@${reference.name}' isn't available before this property, where the variable would be declared.` };
		}
	}

	// A value that Jolt wouldn't read as an expression (e.g. a path, or a literal) is made into one.
	const isExpression = /^[#(@[{!]/.test(selectedText);
	const name = getUniqueName(text, suggestName(selected));
	const value = selected.length === 1 && selected[0].kind === 'path'
		? `#valueOf(${selectedText})`
		: isExpression && !hasOperators ? selectedText : `(${selectedText})`;
	const insertion = getDeclarationInsertion(text, selection.start, name, value);

	if (!insertion) {
		return undefined;
	}

	const edits: TextEdit[] = [
		{ offset: insertion.offset, length: 0, text: insertion.text },
		{ offset: selected[0].start, length: lastToken.end - selected[0].start, text: `@${name}` }
	];

	return { title, edits, name, referenceOffset: selected[0].start + insertion.text.length + 1 };
}

/**
 * Gets the refactoring that inlines the declared variable at the given offset (its declaration or a reference to it):
 * each reference is replaced with its value, and the declaration is removed. Returns undefined when the offset isn't
 * on such a variable, or the reason when it can't be inlined.
 */
export function getInlineVariable(text: string, offset: number, read: ExpressionReader): Refactoring | undefined {
	const reference = getVariableReferenceAt(text, offset);
	const binding = reference?.binding;

	if (!binding || binding.kind !== 'declared' || !binding.declaration) {
		return undefined;
	}

	const title = `Inline '@${binding.name}'`;
	const root = parseTree(text, [], { allowTrailingComma: true });
	const key = root && findNodeAtOffset(root, binding.declaration.start, true);
	const property = key?.parent;

	// Only a property that is a declaration ("@x": ...) can be inlined, not the result of a method ("... into @x").
	if (!key || !property || property.type !== 'property' || !/^\s*@\w+\s*$/.test(String(key.value)) || !property.children?.[1]) {
		return undefined;
	}

	const valueNode = property.children[1];
	const valueText = text.slice(valueNode.offset, valueNode.offset + valueNode.length);
	const occurrences = getVariableOccurrences(text, binding).filter(x => x.start !== binding.declaration!.start);
	const expression = toInlineExpression(text, valueNode, read);
	const edits: TextEdit[] = [];

	if (expression === 'unreadable') {
		return undefined;
	}

	for (const occurrence of occurrences) {
		const node = findNodeAtOffset(root!, occurrence.start, true)!;
		const content = getStringContent(text, node);

		// The variables that the value uses must be the same ones where it's used.
		for (const used of getAllVariableReferences(text)) {
			if (used.span.start < valueNode.offset || used.span.end > valueNode.offset + valueNode.length || isDeclaredWithin(used.binding, { start: valueNode.offset, end: valueNode.offset + valueNode.length })) {
				continue;
			}

			if (!sameBinding(resolveVariableAt(text, occurrence.start - 1, used.name), used.binding)) {
				return { title, disabled: `The value of '@${binding.name}' uses '@${used.name}', which is another variable where '@${binding.name}' is used.` };
			}
		}

		// A string that is just the variable takes its value as it's declared, whatever it is.
		if (content.trim() === `@${binding.name}` && !isPropertyName(node)) {
			edits.push({ offset: node.offset, length: node.length, text: valueText });
			continue;
		}

		const found = readExpression(text, occurrence.start, read);

		if (!found) {
			return undefined;
		}

		const { tokens } = found;
		const index = tokens.findIndex(x => x.kind === 'var' && x.start === occurrence.start - 1);
		const before = tokens[index - 1];
		const after = tokens[index + 1];

		if (before?.kind === 'open' && tokens[index - 2]?.kind === 'name' && tokens[index - 2].text === 'nameOf') {
			return { title, disabled: `'@${binding.name}' is given to #nameOf, which needs the variable itself.` };
		}

		if (!expression) {
			return { title, disabled: `The value of '@${binding.name}' can only replace a reference that is the whole of a value.` };
		}

		// A loop's, alias's or match's source must be a path or a variable.
		const keyMethod = isPropertyName(node) && tokens[1]?.kind === 'name' && /^(foreach|using|match)$/.test(tokens[1].text) ? tokens[1].text : undefined;

		if (keyMethod && tokens[index]?.depth === 1 && !expression.isVariable) {
			return { title, disabled: `'@${binding.name}' is the source of #${keyMethod}, which must be a path or a variable.` };
		}

		if (after && (after.kind === 'step' || (after.kind === 'open' && after.text === '[')) && !expression.isVariable && !(expression.isCall && after.kind === 'open')) {
			return { title, disabled: `'@${binding.name}' is dereferenced or indexed where it's used, which its value can't be.` };
		}

		// Parentheses keep the value together, apart from where it's a whole argument or element on its own.
		const isWholeArgument = before !== undefined && after !== undefined && /^(open|comma)$/.test(before.kind) && /^(close|comma)$/.test(after.kind);
		const replacement = expression.isPrimary || isWholeArgument ? expression.text : `(${expression.text})`;

		edits.push({ offset: occurrence.start - 1, length: occurrence.end - occurrence.start + 1, text: replacement });
	}

	edits.push(removeProperty(text, property));

	return { title, edits: edits.sort((a, b) => a.offset - b.offset) };
}

/** Whether a token is a variable that is dereferenced null-safely (e.g. "@x" in "@x?.name"). */
function isNullSafeVariable(expression: JoltExpression, token: Token): boolean {
	return token.kind === 'var' && expression.tokens.some(x => x.start === token.start && x.category === 'NullSafeRangeVariableDereference');
}

/** A variable's value written as an expression, to replace references to it, with what kind of operand it is. */
interface InlineExpression {
	text: string;
	/** Whether it can be used anywhere without parentheses (e.g. a method call or a variable). */
	isPrimary: boolean;
	isVariable: boolean;
	isCall: boolean;
}

/**
 * Gets a variable's value as an expression, or undefined when it can only replace a whole value (an object or an
 * array), or 'unreadable' when Jolt couldn't read it.
 */
function toInlineExpression(text: string, value: Node, read: ExpressionReader): InlineExpression | 'unreadable' | undefined {
	const raw = text.slice(value.offset, value.offset + value.length);

	if (value.type === 'number' || value.type === 'boolean' || value.type === 'null') {
		return { text: raw, isPrimary: !raw.startsWith('-'), isVariable: false, isCall: false };
	}

	if (value.type !== 'string') {
		return undefined;
	}

	const content = getStringContent(text, value);
	const found = read(value.offset + 1);

	if (!found) {
		return 'unreadable';
	}

	if (!found.isExpression) {
		// Literal text becomes a Jolt string literal, with its quotes and braces doubled so that they stay text. It's the
		// raw text of the JSON string, so a JSON escape sequence (e.g. \") stays as it is, and stays valid JSON.
		return { text: `'${content.replace(/['{}]/g, '$&$&')}'`, isPrimary: false, isVariable: false, isCall: false };
	}

	if (found.error) {
		return 'unreadable';
	}

	const tokens = toTokens(text, found);
	const top = tokens.filter(x => x.depth === 0);
	const isVariable = top.length > 0 && top[0].kind === 'var' && top.every(x => x.kind === 'var' || x.kind === 'step')
		&& !top.some(x => x.text.startsWith('?') || isNullSafeVariable(found, x));
	const isCall = top.length >= 3 && top[0].kind === 'hash' && top[1].kind === 'name' && top[2].kind === 'open' && findClose(tokens, tokens.indexOf(top[2])) === tokens.length - 1;
	const isGroup = top[0]?.kind === 'open' && findClose(tokens, 0) === tokens.length - 1;

	return { text: content.trim(), isPrimary: isVariable || isCall || isGroup, isVariable, isCall };
}

/** Removes a property along with the comma and whitespace that separate it from the one after it (or before it). */
function removeProperty(text: string, property: Node): TextEdit {
	const siblings = property.parent?.children ?? [];
	const index = siblings.indexOf(property);
	const next = siblings[index + 1];
	const previous = siblings[index - 1];

	if (next) {
		return { offset: property.offset, length: next.offset - property.offset, text: '' };
	}

	if (previous) {
		const start = previous.offset + previous.length;

		return { offset: start, length: property.offset + property.length - start, text: '' };
	}

	return { offset: property.offset, length: property.length, text: '' };
}

function getEnclosingProperty(text: string, offset: number): Node | undefined {
	const root = parseTree(text, [], { allowTrailingComma: true });
	let property: Node | undefined = root && findNodeAtOffset(root, offset, true);

	while (property && (property.type !== 'property' || isMatchCase(property))) {
		property = property.parent;
	}

	return property;
}

function isDeclaredWithin(binding: VariableBinding | undefined, span: Span): boolean {
	return binding?.declaration !== undefined && binding.declaration.start >= span.start && binding.declaration.end <= span.end;
}

function sameBinding(a: VariableBinding | undefined, b: VariableBinding | undefined): boolean {
	return a?.name === b?.name && a?.kind === b?.kind && a?.declaration?.start === b?.declaration?.start;
}

/** Suggests a variable name for a selection: the last property of a path or variable, or the method that it calls. */
function suggestName(selected: Token[]): string {
	const top = selected.filter(x => x.depth === selected[0].depth);

	// An expression with operators isn't named after any one of its operands.
	if (top.some(x => x.kind === 'operator' || x.kind === 'not')) {
		return 'value';
	}

	const lastName = [...top].reverse().find(x => x.kind === 'step' || x.kind === 'path' || x.kind === 'name' || x.kind === 'var');
	let name: string | undefined;

	if (lastName?.kind === 'path') {
		name = [...lastName.text.matchAll(/[\p{L}_][\p{L}\p{N}_]*/gu)].pop()?.[0];
	} else if (lastName?.kind === 'step') {
		name = lastName.text.replace(/^\??\./, '');
	} else if (lastName?.kind === 'name') {
		name = lastName.text.replace(/^(get|lookup|find|to)(?=[A-Z])/, '');
	} else if (lastName?.kind === 'var') {
		name = lastName.text.slice(1);
	}

	return name ? name.charAt(0).toLowerCase() + name.slice(1) : 'value';
}

/** Makes a name unique among the variables used anywhere in the transformer, by adding a number when needed. */
function getUniqueName(text: string, name: string): string {
	const used = new Set(['params', ...getAllVariableReferences(text).map(x => x.name)]);

	if (!used.has(name)) {
		return name;
	}

	let i = 2;

	while (used.has(`${name}${i}`)) {
		i++;
	}

	return `${name}${i}`;
}
