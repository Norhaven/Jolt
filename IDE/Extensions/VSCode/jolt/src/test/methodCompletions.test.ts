import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { ExpressionContext } from '../language/context';
import { formatJoltTypes, LibraryMethod, libraryMethods, libraryVersion, MethodTarget } from '../language/library';
import { formatDocumentation, formatSignature, getMethodCompletions, getNamespaceCompletions, isAfterNamespaceQualifier } from '../language/methodCompletions';

function complete(target: MethodTarget, textBeforeCursor: string, includeUnsafeMethods = false) {
	const context: ExpressionContext = { target, textBeforeCursor };

	return getMethodCompletions(context, libraryMethods, { includeUnsafeMethods });
}

function names(target: MethodTarget, textBeforeCursor: string, includeUnsafeMethods = false) {
	return complete(target, textBeforeCursor, includeUnsafeMethods)?.map(x => x.method.name);
}

function snippetFor(target: MethodTarget, textBeforeCursor: string, name: string) {
	return complete(target, textBeforeCursor)?.find(x => x.method.name === name)?.snippet;
}

test('no completions unless a method name is being written', () => {
	assert.equal(complete('propertyValue', '$.some.path'), undefined);
	assert.equal(complete('propertyValue', '@x > '), undefined);
});

test('property values offer value methods but not property name methods', () => {
	const offered = names('propertyValue', '#');

	assert.ok(offered?.includes('toUpperCase'));
	assert.ok(offered?.includes('valueOf'));
	assert.ok(!offered?.includes('foreach'));
	assert.ok(!offered?.includes('is'));
});

test('unsafe methods are only offered when enabled', () => {
	assert.ok(!names('propertyValue', '#')?.includes('eval'));
	assert.ok(names('propertyValue', '#', true)?.includes('eval'));
});

test('property names offer key methods but not match arms', () => {
	const offered = names('propertyName', '#');

	assert.ok(offered?.includes('foreach'));
	assert.ok(offered?.includes('nameOf'));
	assert.ok(!offered?.includes('is'));
	assert.ok(!offered?.includes('toUpperCase'));
});

test('match cases offer only match arms', () => {
	assert.deepEqual(names('matchBlock', '#')?.sort(), ['default', 'given', 'is']);
});

test('statement blocks offer only statements', () => {
	assert.deepEqual(names('statementBlock', '#')?.sort(), ['removeAt', 'setAt', 'when']);
});

test('value generators in property names include the into clause', () => {
	assert.equal(snippetFor('propertyName', '#', 'foreach'), 'foreach(${1:@x} in ${2:\\$.path}) into \'${3:name}\'$0');
	assert.equal(snippetFor('propertyName', '#', 'using'), 'using(${1:\\$.path} as ${2:@x}) into \'${3:name}\'$0');
});

test('optional parameters are left out of the snippet', () => {
	assert.equal(snippetFor('propertyValue', '#', 'orderBy'), 'orderBy(${1:value})$0');
});

test('the partially typed method name is replaced', () => {
	assert.equal(complete('propertyValue', '#toU')?.[0].replaceLength, 3);
});

test('piped methods leave out the first parameter', () => {
	assert.equal(snippetFor('propertyValue', '$.a->#', 'select'), 'select(${1:@x}: ${2:expression})$0');
	assert.equal(snippetFor('propertyValue', '$.a -> #', 'toUpperCase'), 'toUpperCase()$0');
});

test('piped methods exclude methods without a value to pipe into', () => {
	const offered = names('propertyValue', '$.a->#');

	assert.ok(!offered?.includes('currentDateTime'));
	assert.ok(!offered?.includes('foreach'));
	assert.ok(offered?.includes('where'));
});

test('completing directly after the pipe operator inserts the hash', () => {
	const completion = complete('propertyValue', '@x->')?.find(x => x.method.name === 'length');

	assert.equal(completion?.snippet, '#length()$0');
	assert.equal(completion?.replaceLength, 0);
});

test('the null-conditional pipe operator is a pipe', () => {
	assert.equal(snippetFor('propertyValue', '@x.name?->#', 'toUpperCase'), 'toUpperCase()$0');
	assert.equal(complete('propertyValue', '@x?->')?.find(x => x.method.name === 'length')?.snippet, '#length()$0');
});

test('signatures mark optional and variadic parameters', () => {
	const method = (name: string) => libraryMethods.find(x => x.name === name)!;

	assert.equal(formatSignature(method('orderBy')), 'orderBy(value, @x: lambda?)');
	assert.equal(formatSignature(method('append')), 'append(value, ...additionalValues)');
	assert.equal(formatSignature(method('append'), true), 'append(...additionalValues)');
});

test('signatures show the variables that each lambda binds', () => {
	const method = (name: string) => libraryMethods.find(x => x.name === name)!;

	assert.equal(formatSignature(method('select')), 'select(value, @x: lambda)');
	assert.equal(formatSignature(method('try')), 'try(body, @e: handleError)');
	assert.equal(formatSignature(method('reduce')), 'reduce(value, @acc;@current: lambda, seed?)');
	assert.equal(formatSignature(method('zip'), true), 'zip(second, @x;@y: lambda)');
});

test('lambda snippets have a placeholder for each variable', () => {
	assert.equal(snippetFor('propertyValue', '$.a->#', 'reduce'), 'reduce(${1:@acc};${2:@current}: ${3:expression})$0');
	assert.equal(snippetFor('propertyValue', '#', 'zip'), 'zip(${1:first}, ${2:second}, ${3:@x};${4:@y}: ${5:expression})$0');
	assert.equal(snippetFor('propertyValue', '#', 'summarizeWith'), 'summarizeWith(${1:value}, ${2:@group}: ${3:expression})$0');
});

test('lambdas without known variables are assumed to bind a single variable', () => {
	const custom: LibraryMethod = {
		name: 'custom',
		validOn: ['propertyValue'],
		isValueGenerator: false,
		isUnsafe: false,
		parameters: [{ name: 'convert', kind: 'lambda', isOptional: false, isVariadic: false, isLazy: false }]
	};

	assert.equal(formatSignature(custom), 'custom(@x: convert)');
	assert.equal(getMethodCompletions({ target: 'propertyValue', textBeforeCursor: '#' }, [custom], { includeUnsafeMethods: false })?.[0].snippet, 'custom(${1:@x}: ${2:expression})$0');
});

test('documentation shows the parameter types and the return type in the signature, when they are known', () => {
	const method = (name: string) => libraryMethods.find(x => x.name === name)!;
	const signatureOf = (m: LibraryMethod) => formatDocumentation(m).split('\n')[1];

	assert.equal(signatureOf(method('padStart')), '#padStart(value: string | number, length: integer, padding?: string | number): string');
	assert.equal(signatureOf(method('isNull')), '#isNull(pathOrValue: any | null): boolean');
	assert.equal(signatureOf({ ...method('padStart'), returnTypes: undefined }), '#padStart(value: string | number, length: integer, padding?: string | number)');
	assert.doesNotMatch(formatDocumentation(method('padStart')), /accepts:\*|\*Returns:\*/, 'because both are in the signature');
	assert.equal(signatureOf({ ...method('padStart'), returnTypes: undefined, returnType: 'PaddedText' }), '#padStart(value: string | number, length: integer, padding?: string | number): PaddedText', 'because a custom method gives its own return type');
});

test('signatures show types only when asked, and lambdas keep their variables', () => {
	const method = (name: string) => libraryMethods.find(x => x.name === name)!;

	assert.equal(formatSignature(method('padStart')), 'padStart(value, length, padding?)');
	assert.equal(formatSignature(method('padStart'), true, { withTypes: true }), 'padStart(length: integer, padding?: string | number): string');
	assert.equal(formatSignature(method('select'), false, { withTypes: true }), 'select(value: array, @x: lambda): array');
	assert.equal(formatSignature(method('append'), false, { withTypes: true }), 'append(value: string | array | object, ...additionalValues: any): string | array | object');
});

test('documentation shows the Jolt version for standard library methods and the file for custom methods', () => {
	const method = libraryMethods.find(x => x.name === 'valueOf')!;

	assert.match(libraryVersion, /^\d+\.\d+\.\d+$/);
	assert.ok(formatDocumentation(method).endsWith(`*Defined in:* Jolt ${libraryVersion} standard library`));
	assert.ok(formatDocumentation({ ...method, source: '.jolt/methods.json' }).endsWith('*Defined in:* `.jolt/methods.json`'));
});

test('every standard library method with parameters says what its first parameter accepts', () => {
	const missing = libraryMethods.filter(x => x.parameters.length > 0 && !x.parameters[0].acceptedTypes?.length).map(x => x.name);

	assert.deepEqual(missing, [], 'because each first parameter should have a [JoltSupportedTypes] attribute');
});

test('every standard library parameter that takes a value says what it accepts', () => {
	// Lambdas and ranges aren't values, and #when's statements are method calls rather than values.
	const missing = libraryMethods.flatMap(x => x.parameters
		.filter(p => p.kind !== 'lambda' && p.kind !== 'range' && !(x.name === 'when' && p.name === 'expressions'))
		.filter(p => !p.acceptedTypes?.length)
		.map(p => `${x.name}.${p.name}`));

	assert.deepEqual(missing, [], 'because each such parameter should have a [JoltSupportedTypes] attribute');
});

test('accepted types are separated with a pipe, with anyOrNull given as any | null', () => {
	assert.equal(formatJoltTypes(undefined), undefined);
	assert.equal(formatJoltTypes([]), undefined);
	assert.equal(formatJoltTypes(['number']), 'number');
	assert.equal(formatJoltTypes(['string', 'number']), 'string | number');
	assert.equal(formatJoltTypes(['anyOrNull']), 'any | null');
	assert.equal(formatJoltTypes(['somethingNewer']), 'somethingNewer', 'because a type from a newer Jolt should still be shown');
});

test('every standard library method says what it returns', () => {
	const missing = libraryMethods.filter(x => !x.returnTypes?.length).map(x => x.name);

	assert.deepEqual(missing, [], 'because each method should have a [return: JoltSupportedTypes] attribute');
});

function custom(name: string, namespace?: string): LibraryMethod {
	return { name, ...(namespace ? { namespace } : {}), validOn: ['propertyValue'], isValueGenerator: false, isUnsafe: false, parameters: [{ name: 'value', kind: 'value', isOptional: false, isVariadic: false, isLazy: false }], source: '.jolt/methods.json' };
}

function completionsFor(textBeforeCursor: string, methods: readonly LibraryMethod[]) {
	return getMethodCompletions({ target: 'propertyValue', textBeforeCursor }, methods, { includeUnsafeMethods: false })!;
}

test('without a namespace being typed, a method in a namespace is offered and inserted by its name alone', () => {
	const methods = [...libraryMethods, custom('shout', 'acme')];
	const completions = completionsFor('#sh', methods).filter(x => x.method.name === 'shout');

	assert.deepEqual(completions.map(x => [x.name, x.snippet, x.replaceLength]), [['shout', 'shout(${1:value})$0', 2]]);
});

test('without a namespace being typed, a method in a namespace whose name alone calls another method is not offered', () => {
	// "trim" alone calls the standard library's #trim, and "format" alone doesn't say which namespace's method it calls.
	const methods = [...libraryMethods, custom('trim', 'acme'), custom('format', 'acme'), custom('format', 'other')];
	const completions = completionsFor('#', methods);

	assert.deepEqual(completions.filter(x => x.method.name === 'trim').map(x => x.method.namespace), [undefined]);
	assert.deepEqual(completions.filter(x => x.method.name === 'format'), []);
	assert.ok(completions.every(x => !x.name.includes('.')), 'because nothing is qualified without a namespace being typed');
});

test('after a namespace and a dot, only the methods directly in that namespace are offered, by their qualified names', () => {
	const methods = [...libraryMethods, custom('shout', 'acme'), custom('trim', 'acme'), custom('cancel', 'acme.orders'), custom('shout', 'other'), custom('region')];
	const completions = completionsFor('#acme.', methods);

	assert.deepEqual(completions.map(x => [x.name, x.replaceLength]), [['acme.shout', 5], ['acme.trim', 5]]);
	assert.equal(completions[0].snippet, 'acme.shout(${1:value})$0');
});

test('a partly typed method name after a namespace keeps to that namespace, and replaces the namespace too', () => {
	const methods = [...libraryMethods, custom('shout', 'acme'), custom('cancel', 'acme.orders'), custom('shout', 'other')];

	assert.deepEqual(completionsFor('#acme.sh', methods).map(x => [x.name, x.replaceLength]), [['acme.shout', 7]]);
	assert.deepEqual(completionsFor('#acme.orders.', methods).map(x => x.name), ['acme.orders.cancel']);
	assert.deepEqual(completionsFor('#unknown.', methods), []);
});

test('a piped method after a namespace is offered by its qualified name', () => {
	const methods = [...libraryMethods, custom('shout', 'acme'), custom('region')];
	const completions = completionsFor('#valueOf($.a)->#acme.s', methods);

	assert.deepEqual(completions.map(x => [x.name, x.replaceLength, x.isPiped]), [['acme.shout', 'acme.s'.length, true]]);
	assert.equal(completions[0].snippet, 'acme.shout()$0');
});

function namespacesFor(textBeforeCursor: string, methods: readonly LibraryMethod[], target: MethodTarget = 'propertyValue') {
	return getNamespaceCompletions({ target, textBeforeCursor }, methods, { includeUnsafeMethods: false });
}

test('without a namespace being typed, the root namespaces are offered, each inserting its dot', () => {
	const methods = [...libraryMethods, custom('shout', 'acme'), custom('cancel', 'acme.orders'), custom('ship', 'acme.orders.items'), custom('format', 'other'), custom('region')];

	assert.deepEqual(namespacesFor('#', methods), [
		{ namespace: 'acme', insertText: 'acme.', replaceLength: 0, methodCount: 3 },
		{ namespace: 'other', insertText: 'other.', replaceLength: 0, methodCount: 1 }
	]);
	assert.deepEqual(namespacesFor('#ac', methods)!.map(x => [x.namespace, x.replaceLength]), [['acme', 2], ['other', 2]]);
});

test('after a namespace and a dot, the namespaces directly within it are offered by their qualified names', () => {
	const methods = [...libraryMethods, custom('shout', 'acme'), custom('cancel', 'acme.orders'), custom('ship', 'acme.orders.items'), custom('list', 'acme.users'), custom('cancel', 'acmex.orders')];

	assert.deepEqual(namespacesFor('#acme.', methods)!.map(x => [x.namespace, x.insertText, x.replaceLength, x.methodCount]), [
		['acme.orders', 'acme.orders.', 5, 2],
		['acme.users', 'acme.users.', 5, 1]
	]);
	assert.deepEqual(namespacesFor('#acme.orders.', methods)!.map(x => x.namespace), ['acme.orders.items']);
	assert.deepEqual(namespacesFor('#acme.orders.items.', methods), []);
	assert.deepEqual(namespacesFor('#acme.ord', methods)!.map(x => [x.namespace, x.replaceLength]), [['acme.orders', 8], ['acme.users', 8]]);
});

test('only namespaces with a method that can be called where the cursor is are offered', () => {
	const statement: LibraryMethod = { ...custom('reset', 'tools'), validOn: ['statementBlock'] };
	const unsafe: LibraryMethod = { ...custom('wipe', 'danger'), isUnsafe: true };
	const methods = [...libraryMethods, custom('shout', 'acme'), statement, unsafe];

	assert.deepEqual(namespacesFor('#', methods)!.map(x => x.namespace), ['acme']);
	assert.equal(namespacesFor('$.a', methods), undefined);
});

test('a namespace after the pipe operator alone inserts the hash of the method name too', () => {
	const methods = [...libraryMethods, custom('shout', 'acme')];

	assert.deepEqual(namespacesFor('#valueOf($.a)->', methods)!.map(x => x.insertText), ['#acme.']);
	assert.deepEqual(namespacesFor('#valueOf($.a)->#', methods)!.map(x => x.insertText), ['acme.']);
});

test('the methods of a namespace are offered when its dot is typed, but not after a dot elsewhere', () => {
	assert.ok(isAfterNamespaceQualifier('#acme.'));
	assert.ok(isAfterNamespaceQualifier('#valueOf($.a)->#acme.orders.'));
	assert.ok(!isAfterNamespaceQualifier('#valueOf($.'));
	assert.ok(!isAfterNamespaceQualifier('#valueOf($.a.'));
	assert.ok(!isAfterNamespaceQualifier('@x.'));
	assert.ok(!isAfterNamespaceQualifier('#acme.sh'));
});

test('the documentation of a method in a namespace gives its qualified name', () => {
	const documentation = formatDocumentation(custom('shout', 'acme'));

	assert.ok(documentation.startsWith('```\n#acme.shout(value)'));
	assert.match(documentation, /\*Namespace:\* `acme`/);
});
