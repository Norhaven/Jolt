/** A position in a document, as the language server gives it (zero-based). */
export interface EvaluationPosition {
	line: number;
	character: number;
}

export interface EvaluationRange {
	start: EvaluationPosition;
	end: EvaluationPosition;
}

/** The kinds of expression that the language server reports evaluations of. */
export type EvaluationKind = 'expression' | 'methodCall' | 'variable' | 'path' | 'propertyDereference' | 'index' | 'operator' | 'logicalNot' | 'arrayLiteral' | 'objectLiteral' | 'interpolatedString';

/**
 * What an expression, or part of one, evaluated to during a preview's run, combining each time it was evaluated (e.g.
 * once for each item of a loop), from the language server's "jolt/transform" request.
 */
export interface EvaluationSummary {
	uri: string;
	range: EvaluationRange;
	/** "expression" for a whole JSON string, or the kind of part of one. */
	kind: EvaluationKind;
	isPropertyName: boolean;
	count: number;
	totalMilliseconds: number;
	selfMilliseconds: number;
	maxMilliseconds: number;
	/** The first few distinct values, as JSON, cut short when they're long. */
	values: string[];
	errorCount?: number;
	errorCode?: string;
	errorMessage?: string;
	/**
	 * The errors within the error, outermost first. A method call's error only says which method failed (JLT541), so
	 * its inner error is the one that says what went wrong.
	 */
	innerErrors?: EvaluationError[];
}

/** An error within an evaluation's error. */
export interface EvaluationError {
	code?: string;
	message: string;
}

/** Which evaluations get inlay hints: whole expressions only, their parts as well, or none. */
export type IntermediateValuesSetting = 'expressions' | 'all' | 'off';

export function getIntermediateValuesSetting(value: unknown): IntermediateValuesSetting {
	return value === 'all' || value === 'off' ? value : 'expressions';
}

/** The longest that a value is shown in an inlay hint, after which it's cut short. */
const maxHintValueLength = 40;

/** How many of the slowest expressions the preview lists. */
export const slowestCount = 3;

/**
 * Formats a time for a hint or the preview, with fewer decimals as it gets longer (e.g. "0.04 ms", "3.1 ms", "120 ms").
 */
export function formatMilliseconds(milliseconds: number): string {
	if (milliseconds < 0.01) {
		return '<0.01 ms';
	}

	if (milliseconds < 1) {
		return `${milliseconds.toFixed(2)} ms`;
	}

	return milliseconds < 10 ? `${milliseconds.toFixed(1)} ms` : `${Math.round(milliseconds)} ms`;
}

function shorten(text: string, length: number): string {
	return text.length > length ? `${text.slice(0, length - 1)}…` : text;
}

/**
 * Gets an evaluation's inlay hint, e.g. "= 42 · 0.3 ms", "×12 = 10, … · 3.1 ms" for one evaluated once for each of
 * 12 items, or "⚠ JLT587 · 0.1 ms" for one that failed, with the code of the innermost Jolt error within its error.
 */
export function formatHintLabel(evaluation: EvaluationSummary): string {
	const count = evaluation.count > 1 ? `×${evaluation.count} ` : '';
	const time = formatMilliseconds(evaluation.totalMilliseconds);
	const code = getInnermostCode(evaluation) ?? 'error';

	if (evaluation.errorCount && evaluation.values.length === 0) {
		return `${count}⚠ ${code} · ${time}`;
	}

	const first = shorten(evaluation.values[0] ?? 'null', maxHintValueLength);
	const more = evaluation.values.length > 1 ? ', …' : '';
	const errors = evaluation.errorCount ? ` ⚠ ${code}` : '';

	return `${count}= ${first}${more}${errors} · ${time}`;
}

/**
 * Gets the code of the innermost Jolt error in an evaluation's error, which says what actually went wrong (e.g. JLT521
 * rather than the JLT541 that only says which method failed). An error from .NET within it has no code, so the
 * innermost one that has a code is used.
 */
export function getInnermostCode(evaluation: EvaluationSummary): string | undefined {
	const inner = [...(evaluation.innerErrors ?? [])].reverse().find(x => x.code);

	return inner?.code ?? evaluation.errorCode;
}

function comparePositions(a: EvaluationPosition, b: EvaluationPosition): number {
	return a.line !== b.line ? a.line - b.line : a.character - b.character;
}

function contains(range: EvaluationRange, position: EvaluationPosition): boolean {
	return comparePositions(range.start, position) <= 0 && comparePositions(position, range.end) <= 0;
}

function size(range: EvaluationRange): number {
	return (range.end.line - range.start.line) * 1_000_000 + (range.end.character - range.start.character);
}

/**
 * Gets the evaluations that get inlay hints for a setting: whole expressions only, or their parts as well.
 */
export function getHintEvaluations(evaluations: readonly EvaluationSummary[], setting: IntermediateValuesSetting): EvaluationSummary[] {
	switch (setting) {
		case 'off':
			return [];
		case 'expressions':
			return evaluations.filter(x => x.kind === 'expression');
		case 'all':
			return [...evaluations];
	}
}

/**
 * Gets the evaluations to show when hovering at a position: the innermost part of an expression there, and the whole
 * expression it's in when that's a different one, innermost first. A part covering the same text as the whole
 * expression (e.g. "#valueOf($.a)" on its own) is shown as the whole expression.
 */
export function findHoverEvaluations(evaluations: readonly EvaluationSummary[], position: EvaluationPosition): EvaluationSummary[] {
	const containing = evaluations.filter(x => contains(x.range, position));
	const whole = containing.find(x => x.kind === 'expression');
	const parts = containing
		.filter(x => x.kind !== 'expression' && !(whole && size(x.range) === size(whole.range)))
		.sort((a, b) => size(a.range) - size(b.range));

	return [...(parts.length > 0 ? [parts[0]] : []), ...(whole ? [whole] : [])];
}

function formatCode(code: string | undefined): string {
	return code ? ` (${code})` : '';
}

const kindNames: Record<EvaluationKind, string> = {
	expression: 'Expression',
	methodCall: 'Method call',
	variable: 'Variable',
	path: 'JSON Path',
	propertyDereference: 'Property',
	index: 'Index',
	operator: 'Operator',
	logicalNot: 'Logical NOT',
	arrayLiteral: 'Array literal',
	objectLiteral: 'Object literal',
	interpolatedString: 'Interpolated string'
};

/**
 * Describes an evaluation in Markdown for a hover: what it evaluated to (each distinct value, up to the few that are
 * kept), how many times, how long it took, and any error.
 */
export function formatHoverMarkdown(evaluation: EvaluationSummary, text?: string): string {
	const lines: string[] = [];
	const times = evaluation.count === 1 ? '' : ` (evaluated ${evaluation.count} times)`;

	lines.push(`**${kindNames[evaluation.kind] ?? evaluation.kind}**${text ? ` \`${shorten(text, 60).replace(/`/g, '\'')}\`` : ''}${times}`);

	if (evaluation.values.length > 0) {
		const label = evaluation.values.length === 1 ? 'Value' : `First ${evaluation.values.length} distinct values`;

		lines.push('', `${label}:`, '', '```json', ...evaluation.values, '```');
	}

	if (evaluation.errorCount) {
		const failed = evaluation.count === 1 ? 'Failed' : `Failed ${evaluation.errorCount} of ${evaluation.count} times`;

		lines.push('', `⚠ ${failed}: ${evaluation.errorMessage ?? 'an error occurred'}${formatCode(evaluation.errorCode)}`);

		for (const inner of evaluation.innerErrors ?? []) {
			lines.push('', `Caused by: ${inner.message}${formatCode(inner.code)}`);
		}
	}

	const longest = evaluation.count > 1 ? ` · longest ${formatMilliseconds(evaluation.maxMilliseconds)}` : '';

	lines.push('', `Time: ${formatMilliseconds(evaluation.totalMilliseconds)} in all · ${formatMilliseconds(evaluation.selfMilliseconds)} of its own${longest}`);

	return lines.join('\n');
}

/**
 * Gets the evaluations that took the most time of their own (leaving out their parts), slowest first, from the
 * previewed transformer's document.
 */
export function getSlowest(evaluations: readonly EvaluationSummary[], count = slowestCount): EvaluationSummary[] {
	return [...evaluations]
		.sort((a, b) => b.selfMilliseconds - a.selfMilliseconds)
		.slice(0, count)
		.filter(x => x.selfMilliseconds > 0);
}

/** One of the slowest expressions listed in the preview. */
export interface SlowExpression {
	/** The expression's text, as written in the transformer. */
	text: string;
	/** Its line in the transformer, from 1. */
	line: number;
	selfMilliseconds: number;
	count: number;
}

/**
 * Describes the slowest expressions for the preview's header comments, e.g. "  12 ms  #sum(@items) (line 4, ×3)".
 */
export function describeSlowest(slowest: readonly SlowExpression[]): string[] {
	if (slowest.length === 0) {
		return [];
	}

	return [
		'Slowest expressions (their own time, approximate):',
		...slowest.map(x => `  ${formatMilliseconds(x.selfMilliseconds).padStart(8)}  ${shorten(x.text.replace(/\s+/g, ' '), 60)} (line ${x.line}${x.count > 1 ? `, ×${x.count}` : ''})`)
	];
}
