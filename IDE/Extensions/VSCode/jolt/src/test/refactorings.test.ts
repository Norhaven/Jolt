import { strict as assert } from 'node:assert';
import { after, before, test } from 'node:test';
import {
	createExpressionReader,
	ExpressionReader,
	Extraction,
	getExtractVariable,
	getInlineVariable,
	getPipeRefactorings,
	getRefactoringOffsets,
	Refactoring,
	TextEdit
} from '../language/refactorings';
import { JoltServer, skipWithoutServer, startServer } from './joltServer';

// Expressions are read by the language server with the Jolt library's tokenizer, as they are in the editor.
let server: JoltServer | undefined;
const options = { skip: skipWithoutServer };

before(async () => {
	server = skipWithoutServer ? undefined : await startServer();
});

after(async () => {
	await server?.stop();
});

/** Reads the strings that the refactorings at the selection need, as the editor does before offering them. */
async function readerFor(text: string, start: number, end = start): Promise<ExpressionReader> {
	return createExpressionReader(await server!.readExpressions(text, getRefactoringOffsets(text, { start, end })));
}

function apply(text: string, edits: readonly TextEdit[]): string {
	return [...edits].sort((a, b) => b.offset - a.offset).reduce((x, edit) => x.slice(0, edit.offset) + edit.text + x.slice(edit.offset + edit.length), text);
}

/** The text with the marker (¦) removed, and the marker's offset. */
function marked(text: string): { text: string; offset: number } {
	return { text: text.replace('¦', ''), offset: text.indexOf('¦') };
}

/** The text with the selection (between the two markers, «...») removed, and the selection. */
function selected(text: string): { text: string; start: number; end: number } {
	const start = text.indexOf('«');
	const end = text.indexOf('»') - 1;

	return { text: text.replace('«', '').replace('»', ''), start, end };
}

async function pipe(value: string): Promise<Refactoring | undefined> {
	const { text, offset } = marked(`{ "a": "${value}" }`);

	return getPipeRefactorings(text, offset, await readerFor(text, offset))[0];
}

async function pipeResult(value: string): Promise<string | undefined> {
	const { text, offset } = marked(`{ "a": "${value}" }`);
	const refactoring = getPipeRefactorings(text, offset, await readerFor(text, offset))[0];

	return refactoring?.edits && apply(text, refactoring.edits).replace(/^\{ "a": "|" \}$/g, '');
}

test('a nested call becomes a pipe from its first argument', options, async () => {
	assert.equal(await pipeResult('#¦toUpperCase(#trim(@x))'), '#trim(@x)->#toUpperCase()');
	assert.equal(await pipeResult('#¦substring(@x.name, 0, 2)'), '@x.name->#substring(0, 2)');
	assert.equal(await pipeResult('#concat(#¦trim(@x), \'!\')'), '#concat(@x->#trim(), \'!\')');
	assert.equal((await pipe('#¦toUpperCase(@x)'))?.title, 'Convert to pipe into \'#toUpperCase\'');
	// Whatever follows the call stays after it.
	assert.equal(await pipeResult('#¦trim(@x)->#length() + 1'), '@x->#trim()->#length() + 1');
});

test('a first argument that can\'t start a pipe is read with #valueOf or put in parentheses', options, async () => {
	assert.equal(await pipeResult('#¦length($.items)'), '#valueOf($.items)->#length()');
	assert.equal(await pipeResult('#¦toString(@a + 1)'), '(@a + 1)->#toString()');
	assert.equal(await pipeResult('#¦toUpperCase(\'text\')'), '(\'text\')->#toUpperCase()');
	assert.equal(await pipeResult('#¦toString(-1)'), '(-1)->#toString()');
	// A null-conditional chain would skip the new call too.
	assert.equal(await pipeResult('#¦trim(@x?.name)'), '(@x?.name)->#trim()');
	assert.equal(await pipeResult('#¦trim(@x?->#first())'), '(@x?->#first())->#trim()');
});

test('lambdas, ranges, and calls without arguments aren\'t piped', options, async () => {
	assert.match((await pipe('#¦count(@x: @x > 1)'))?.disabled ?? '', /lambda/);
	assert.match((await pipe('#¦reduce(@a;@b: @a + @b)'))?.disabled ?? '', /lambda/);
	assert.match((await pipe('#¦first()'))?.disabled ?? '', /no arguments/);
	assert.match((await pipe('#¦x(1..3)'))?.disabled ?? '', /range/);
	assert.equal(await pipe('#valueOf(\'¦text\')'), undefined);
});

test('a pipe becomes a nested call with the piped value as its first argument', options, async () => {
	assert.equal(await pipeResult('#trim(@x)->#¦toUpperCase()'), '#toUpperCase(#trim(@x))');
	assert.equal(await pipeResult('@x.name->#¦substring(0, 2)'), '#substring(@x.name, 0, 2)');
	assert.equal(await pipeResult('@x->#trim()->#¦length()'), '#length(@x->#trim())');
	assert.equal(await pipeResult('@x->#¦trim()->#length()'), '#trim(@x)->#length()');
	assert.equal(await pipeResult('@x  ->  #¦trim()'), '#trim(@x)');
	// Only the operand before the pipe is piped, and parentheses around it aren't needed as an argument.
	assert.equal(await pipeResult('@a + @x->#¦length()'), '@a + #length(@x)');
	assert.equal(await pipeResult('!(@a + 1)->#¦toString()'), '!#toString(@a + 1)');
	assert.equal((await pipe('#trim(@x)->#¦toUpperCase()'))?.title, 'Convert to nested call of \'#toUpperCase\'');
});

test('a null-conditional pipe isn\'t made a nested call', options, async () => {
	assert.match((await pipe('@x?->#¦trim()'))?.disabled ?? '', /null-conditional pipe/);
	assert.match((await pipe('@x?.name->#¦trim()'))?.disabled ?? '', /null-conditional/);
	assert.match((await pipe('@x?->#first()->#¦trim()'))?.disabled ?? '', /null-conditional/);
});

test('an expression that Jolt can\'t read isn\'t refactored', options, async () => {
	// Jolt requires the "#" of a piped method.
	assert.equal(await pipe('@x->¦trim()'), undefined);
	assert.equal(await pipe('#¦trim(@x) = 1'), undefined);
});

test('a property name\'s own method isn\'t converted, but calls within its arguments are', options, async () => {
	const key = marked('{ "#¦valueOf($.a)": 1 }');

	assert.deepEqual(getPipeRefactorings(key.text, key.offset, await readerFor(key.text, key.offset)), []);

	const argument = marked('{ "#if(#¦isEmpty($.a), \'x\', \'y\')": 1 }');
	const result = getPipeRefactorings(argument.text, argument.offset, await readerFor(argument.text, argument.offset))[0];

	assert.equal(apply(argument.text, result.edits!), '{ "#if(#valueOf($.a)->#isEmpty(), \'x\', \'y\')": 1 }');
});

test('escape sequences in a string are kept as they are written', options, async () => {
	assert.equal(await pipeResult('#¦trim(\'caf\\u00e9\')'), '(\'caf\\u00e9\')->#trim()');
});

async function extract(transformer: string): Promise<{ text: string; refactoring: Extraction | undefined }> {
	const { text, start, end } = selected(transformer);

	return { text, refactoring: getExtractVariable(text, { start, end }, await readerFor(text, start, end)) };
}

async function extractResult(transformer: string): Promise<string | undefined> {
	const { text, refactoring } = await extract(transformer);

	return refactoring?.edits && apply(text, refactoring.edits);
}

async function extractDisabled(transformer: string): Promise<string> {
	return (await extract(transformer)).refactoring?.disabled ?? '';
}

test('an expression is extracted to a variable declared before its property', options, async () => {
	assert.equal(
		await extractResult('{\n    "total": "«#sum(@items)» * 2"\n}'),
		'{\n    "@sum": "#sum(@items)",\n    "total": "@sum * 2"\n}');
	assert.equal(
		await extractResult('{ "a": 1, "b": "#concat(«$.order.country», \'!\')" }'),
		'{ "a": 1, "@country": "#valueOf($.order.country)", "b": "#concat(@country, \'!\')" }');
	assert.equal(
		await extractResult('{ "b": "#if(«@a + 1» > 2, 1, 2)" }'),
		'{ "@value": "(@a + 1)", "b": "#if(@value > 2, 1, 2)" }');
	// The whole value can be extracted, and its name doesn't clash with other variables.
	assert.equal(
		await extractResult('{ "@lookupRegion": 1, "b": "«#lookupRegion($.c)»" }'),
		'{ "@lookupRegion": 1, "@region": "#lookupRegion($.c)", "b": "@region" }');
});

test('the extracted variable\'s reference is where it can be renamed', options, async () => {
	const { text, refactoring } = await extract('{ "b": "#trim(«@x.name»)" }');
	const result = apply(text, refactoring!.edits!);

	assert.equal(result, '{ "@name": "@x.name", "b": "#trim(@name)" }');
	assert.equal(result.slice(refactoring!.referenceOffset!, refactoring!.referenceOffset! + 4), 'name');
});

test('only a whole operand that binds as it does now is extracted', options, async () => {
	// Part of a name, a call's name, part of a pipe, or several arguments.
	assert.equal((await extract('{ "b": "#«trim»(@x)" }')).refactoring, undefined);
	assert.equal((await extract('{ "b": "@x->«#trim()»" }')).refactoring, undefined);
	assert.equal((await extract('{ "b": "#concat(«@a, @b»)" }')).refactoring, undefined);
	// Operators that would bind differently.
	assert.match(await extractDisabled('{ "b": "@a - «@b - @c»" }'), /only part of an expression/);
	assert.match(await extractDisabled('{ "b": "«@a + @b» * 2" }'), /only part of an expression/);
	assert.match(await extractDisabled('{ "b": "«@a + @b»->#toString()" }'), /only part of an expression/);
	assert.equal(await extractResult('{ "b": "«@a - @b» - @c" }'), '{ "@value": "(@a - @b)", "b": "@value - @c" }');
	// Modulo binds as tightly as multiplication and division, from left to right.
	assert.match(await extractDisabled('{ "b": "«@a + @b» % 2" }'), /only part of an expression/);
	assert.match(await extractDisabled('{ "b": "@a % «@b * @c»" }'), /only part of an expression/);
	assert.equal(await extractResult('{ "b": "«@a * @b» % @c" }'), '{ "@value": "(@a * @b)", "b": "@value % @c" }');
	assert.equal(await extractResult('{ "b": "@a + «@b % @c»" }'), '{ "@value": "(@b % @c)", "b": "@a + @value" }');
	// Something only evaluated when needed.
	assert.match(await extractDisabled('{ "b": "@x != null && «@x.a» > 1" }'), /only evaluated when needed/);
	// Property names, and literal text.
	assert.equal((await extract('{ "«#valueOf($.a)»": 1 }')).refactoring, undefined);
	assert.equal((await extract('{ "b": "«plain» text" }')).refactoring, undefined);
});

test('an expression using a variable that isn\'t available before its property isn\'t extracted', options, async () => {
	assert.match(await extractDisabled('{ "#foreach(@item in $.items) into \'out\'": "«@item.name»" }'), /'@item' isn't available/);
	assert.match(await extractDisabled('{ "b": "#count(@xs, @x: «@x.a» > 1)" }'), /'@x' isn't available/);
	// Within a loop's template object, the declaration goes inside it, where the loop item is available.
	assert.equal(
		await extractResult('{ "#foreach(@item in $.items) into \'out\'": [{ "name": "#trim(«@item.name»)" }] }'),
		'{ "#foreach(@item in $.items) into \'out\'": [{ "@name": "@item.name", "name": "#trim(@name)" }] }');
	// A lambda that is wholly selected keeps its own parameter.
	assert.equal(
		await extractResult('{ "b": "«#count(@xs, @x: @x > 1)»" }'),
		'{ "@count": "#count(@xs, @x: @x > 1)", "b": "@count" }');
});

async function inline(transformer: string): Promise<Refactoring | undefined> {
	const { text, offset } = marked(transformer);

	return getInlineVariable(text, offset, await readerFor(text, offset));
}

async function inlineResult(transformer: string): Promise<string | undefined> {
	const refactoring = await inline(transformer);

	return refactoring?.edits && apply(marked(transformer).text, refactoring.edits);
}

async function inlineDisabled(transformer: string): Promise<string> {
	return (await inline(transformer))?.disabled ?? '';
}

test('a variable is inlined into each of its references, and its declaration removed', options, async () => {
	assert.equal(
		await inlineResult('{\n    "@¦total": "#sum(@items)",\n    "a": "@total * 2",\n    "b": "#toString(@total)"\n}'),
		'{\n    "a": "#sum(@items) * 2",\n    "b": "#toString(#sum(@items))"\n}');
	assert.equal((await inline('{ "@x": 1, "a": "@¦x" }'))?.title, 'Inline \'@x\'');
	// From the last property, the comma before it goes.
	assert.equal(await inlineResult('{ "a": "@x", "@¦x": 2 }'), '{ "a": "@x" }');
});

test('a value is put in parentheses where it would otherwise bind differently', options, async () => {
	assert.equal(await inlineResult('{ "@¦x": "(@a + 1)", "b": "@x * 2" }'), '{ "b": "(@a + 1) * 2" }');
	assert.equal(await inlineResult('{ "@¦x": "(@a + 1)", "b": "@x % 2" }'), '{ "b": "(@a + 1) % 2" }');
	assert.equal(await inlineResult('{ "@¦x": "!@a", "b": "@x->#toString()" }'), '{ "b": "(!@a)->#toString()" }');
	assert.equal(await inlineResult('{ "@¦x": "@a.b", "b": "@x.c" }'), '{ "b": "@a.b.c" }');
	assert.equal(await inlineResult('{ "@¦x": "#a()", "b": "@x[0]" }'), '{ "b": "#a()[0]" }');
	assert.match(await inlineDisabled('{ "@¦x": "(@a + 1)", "b": "@x.c" }'), /dereferenced or indexed/);
	assert.match(await inlineDisabled('{ "@¦x": "@a?.b", "b": "@x.c" }'), /dereferenced or indexed/);
});

test('a reference that is a whole value takes the declared value as it is', options, async () => {
	assert.equal(await inlineResult('{ "@¦x": { "a": [1] }, "b": "@x" }'), '{ "b": { "a": [1] } }');
	assert.equal(await inlineResult('{ "@¦x": "literal text", "b": "@x", "c": "#concat(@x, \'!\')" }'), '{ "b": "literal text", "c": "#concat(\'literal text\', \'!\')" }');
	assert.equal(await inlineResult('{ "@¦x": 3, "b": "@x", "c": "#toString(@x)" }'), '{ "b": 3, "c": "#toString(3)" }');
	assert.match(await inlineDisabled('{ "@¦x": [1], "b": "#length(@x)" }'), /whole of a value/);
	// Quotes and braces are doubled in a string literal, so that they stay text, and a backslash is text as it is.
	assert.equal(
		await inlineResult('{ "@¦x": "it\'s {b} C:\\\\", "c": "#concat(@x, \'!\')" }'),
		'{ "c": "#concat(\'it\'\'s {{b}} C:\\\\\', \'!\')" }');
	assert.equal(await inlineResult('{ "@¦x": "a {b}", "c": "@x" }'), '{ "c": "a {b}" }');
});

test('an expression interpolated in a string literal can be extracted to a variable', options, async () => {
	assert.equal(
		await extractResult('{ "a": "#trim(\'Hi {«#valueOf($.name)»}!\')" }'),
		'{ "@valueOf": "#valueOf($.name)", "a": "#trim(\'Hi {@valueOf}!\')" }');
});

test('a variable is only inlined where its value means the same', options, async () => {
	// Another @a is in scope where @x is used.
	assert.match(
		await inlineDisabled('{ "@a": 1, "@¦x": "@a + 1", "#foreach(@a in $.items) into \'out\'": "@x" }'),
		/uses '@a', which is another variable/);
	assert.match(await inlineDisabled('{ "@¦x": 1, "#nameOf(@x)": 2 }'), /#nameOf/);
	assert.match(await inlineDisabled('{ "@¦xs": "#valueOf($.items)", "#foreach(@x in @xs) into \'out\'": "@x" }'), /source of #foreach/);
	assert.equal(
		await inlineResult('{ "@¦xs": "@all.items", "#foreach(@x in @xs) into \'out\'": "@x" }'),
		'{ "#foreach(@x in @all.items) into \'out\'": "@x" }');
	// Only declarations are inlined, not loop items or results of methods.
	assert.equal(await inline('{ "#foreach(@¦item in $.items) into \'out\'": "@item" }'), undefined);
});
