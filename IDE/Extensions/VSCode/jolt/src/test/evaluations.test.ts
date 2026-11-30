import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import {
	describeSlowest,
	EvaluationSummary,
	findHoverEvaluations,
	formatHintLabel,
	formatHoverMarkdown,
	formatMilliseconds,
	getHintEvaluations,
	getIntermediateValuesSetting,
	getSlowest
} from '../language/evaluations';
import { renderPreview } from '../language/preview';

/** An evaluation on line 0, from one character to another, with what's left out taken from a single quick evaluation. */
function evaluation(start: number, end: number, overrides: Partial<EvaluationSummary> = {}): EvaluationSummary {
	return {
		uri: 'file:///a.jolt.json',
		range: { start: { line: 0, character: start }, end: { line: 0, character: end } },
		kind: 'expression',
		isPropertyName: false,
		count: 1,
		totalMilliseconds: 0.5,
		selfMilliseconds: 0.1,
		maxMilliseconds: 0.5,
		values: ['42'],
		...overrides
	};
}

test('times are shown with fewer decimals as they get longer', () => {
	assert.equal(formatMilliseconds(0.001), '<0.01 ms');
	assert.equal(formatMilliseconds(0.042), '0.04 ms');
	assert.equal(formatMilliseconds(3.14), '3.1 ms');
	assert.equal(formatMilliseconds(123.4), '123 ms');
});

test('a hint shows the value and time, and how many times it was evaluated when more than once', () => {
	assert.equal(formatHintLabel(evaluation(0, 5)), '= 42 · 0.50 ms');
	assert.equal(formatHintLabel(evaluation(0, 5, { count: 12, values: ['10', '20', '30'], totalMilliseconds: 3.1 })), '×12 = 10, … · 3.1 ms');
});

test('a hint cuts a long value short', () => {
	const label = formatHintLabel(evaluation(0, 5, { values: [`"${'a'.repeat(100)}"`] }));

	assert.match(label, /^= "a+… · 0\.50 ms$/);
	assert.ok(label.length < 60);
});

test('a hint shows the error code of an expression that failed', () => {
	assert.equal(formatHintLabel(evaluation(0, 5, { values: [], errorCount: 1, errorCode: 'JLT587' })), '⚠ JLT587 · 0.50 ms');
	// One that only failed some of the times shows a value as well.
	assert.equal(formatHintLabel(evaluation(0, 5, { count: 3, values: ['1'], errorCount: 1, errorCode: 'JLT587' })), '×3 = 1 ⚠ JLT587 · 0.50 ms');
});

test('a hint shows the code of the innermost Jolt error within a method call\'s error', () => {
	const failed = (innerErrors: { code?: string; message: string }[], values: string[] = []) =>
		formatHintLabel(evaluation(0, 5, { values, errorCount: 1, errorCode: 'JLT541', innerErrors }));

	assert.equal(failed([{ code: 'JLT541', message: 'Call to method \'toInteger\'' }, { code: 'JLT521', message: 'Unable to loop' }]), '⚠ JLT521 · 0.50 ms');
	// An error from .NET has no code, so the innermost one that has a code is shown.
	assert.equal(failed([{ code: 'JLT541', message: 'Call to method \'toInteger\'' }, { message: 'Not a number' }]), '⚠ JLT541 · 0.50 ms');
	assert.equal(failed([{ message: 'Not a number' }]), '⚠ JLT541 · 0.50 ms');
	assert.equal(failed([{ code: 'JLT587', message: 'Unable to divide by zero' }], ['1']), '= 1 ⚠ JLT587 · 0.50 ms');
});

test('hints are for whole expressions, unless the parts are asked for too', () => {
	const evaluations = [evaluation(0, 20), evaluation(0, 10, { kind: 'methodCall' }), evaluation(2, 5, { kind: 'path' })];

	assert.deepEqual(getHintEvaluations(evaluations, 'expressions').map(x => x.kind), ['expression']);
	assert.deepEqual(getHintEvaluations(evaluations, 'all').map(x => x.kind), ['expression', 'methodCall', 'path']);
	assert.deepEqual(getHintEvaluations(evaluations, 'off'), []);
});

test('the setting is read as whole expressions unless it is all or off', () => {
	assert.equal(getIntermediateValuesSetting('all'), 'all');
	assert.equal(getIntermediateValuesSetting('off'), 'off');
	assert.equal(getIntermediateValuesSetting(undefined), 'expressions');
	assert.equal(getIntermediateValuesSetting('other'), 'expressions');
});

test('a hover shows the innermost part at the position, then the whole expression', () => {
	// "#valueOf($.a) + 1": the whole expression and operator cover it all, the method call its start, and the path within it.
	const evaluations = [
		evaluation(0, 17),
		evaluation(0, 17, { kind: 'operator' }),
		evaluation(0, 13, { kind: 'methodCall' }),
		evaluation(9, 12, { kind: 'path' })
	];

	assert.deepEqual(findHoverEvaluations(evaluations, { line: 0, character: 10 }).map(x => x.kind), ['path', 'expression']);
	assert.deepEqual(findHoverEvaluations(evaluations, { line: 0, character: 2 }).map(x => x.kind), ['methodCall', 'expression']);
	// The operator covers the same text as the whole expression, so only the whole expression is shown.
	assert.deepEqual(findHoverEvaluations(evaluations, { line: 0, character: 15 }).map(x => x.kind), ['expression']);
	assert.deepEqual(findHoverEvaluations(evaluations, { line: 1, character: 0 }), []);
});

test('a hover describes the values, times and error', () => {
	const markdown = formatHoverMarkdown(evaluation(0, 5, {
		kind: 'methodCall',
		count: 4,
		values: ['1', '2'],
		errorCount: 2,
		errorCode: 'JLT587',
		errorMessage: 'Unable to divide by zero',
		totalMilliseconds: 12,
		selfMilliseconds: 2.5,
		maxMilliseconds: 6
	}), '#valueOf($.a)');

	assert.match(markdown, /^\*\*Method call\*\* `#valueOf\(\$\.a\)` \(evaluated 4 times\)/);
	assert.match(markdown, /First 2 distinct values:\n\n```json\n1\n2\n```/);
	assert.match(markdown, /⚠ Failed 2 of 4 times: Unable to divide by zero \(JLT587\)/);
	assert.match(markdown, /Time: 12 ms in all · 2.5 ms of its own · longest 6.0 ms/);
});

test('a hover describes the errors within a method call\'s error, outermost first', () => {
	const markdown = formatHoverMarkdown(evaluation(0, 5, {
		kind: 'methodCall',
		values: [],
		errorCount: 1,
		errorCode: 'JLT541',
		errorMessage: 'Call to method \'foreach\' caused an exception, check inner exception for details',
		innerErrors: [
			{ code: 'JLT541', message: 'Call to method \'toInteger\' caused an exception, check inner exception for details' },
			{ message: 'The input string \'a\' was not in a correct format.' }
		]
	}));

	assert.match(markdown, /⚠ Failed: Call to method 'foreach' caused an exception, check inner exception for details \(JLT541\)\n\nCaused by: Call to method 'toInteger' caused an exception, check inner exception for details \(JLT541\)\n\nCaused by: The input string 'a' was not in a correct format\.\n/);
});

test('the slowest expressions are those with the most time of their own', () => {
	const evaluations = [
		evaluation(0, 5, { selfMilliseconds: 1 }),
		evaluation(0, 5, { selfMilliseconds: 9 }),
		evaluation(0, 5, { selfMilliseconds: 0 }),
		evaluation(0, 5, { selfMilliseconds: 4 }),
		evaluation(0, 5, { selfMilliseconds: 2 })
	];

	assert.deepEqual(getSlowest(evaluations).map(x => x.selfMilliseconds), [9, 4, 2]);
	assert.deepEqual(getSlowest([evaluation(0, 5, { selfMilliseconds: 0 })]), []);
});

test('the preview lists the slowest expressions after a run', () => {
	const lines = renderPreview({
		state: { kind: 'result', result: { outcome: 'success', output: '{}', elapsedMilliseconds: 20 } },
		slowest: [
			{ text: '#sum(@items)', line: 4, selfMilliseconds: 12.3, count: 3 },
			{ text: '#valueOf(\n  $.a)', line: 2, selfMilliseconds: 0.5, count: 1 }
		]
	}).split('\n');

	assert.deepEqual(lines.slice(0, 4), [
		'// Ran in 20 ms.',
		'// Slowest expressions (their own time, approximate):',
		'//      12 ms  #sum(@items) (line 4, ×3)',
		'//    0.50 ms  #valueOf( $.a) (line 2)'
	]);
	assert.deepEqual(describeSlowest([]), []);
});
