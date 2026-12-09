import { ExpressionContext } from './context';
import { formatJoltTypes, getQualifiedName, LibraryMethod, LibraryParameter, libraryVersion, MethodTarget, resolveMethod } from './library';

export interface MethodCompletion {
	method: LibraryMethod;
	/**
	 * The name that the snippet calls the method by: its qualified name (e.g. "acme.reverse") when its namespace is
	 * being typed (e.g. "#acme."), or otherwise its name alone.
	 */
	name: string;
	/** The text to insert, in VS Code snippet syntax. */
	snippet: string;
	/** The number of characters before the cursor that the snippet replaces (the partially typed method name). */
	replaceLength: number;
	/** Whether the method is being called with the pipe operator, which supplies its first parameter. */
	isPiped: boolean;
}

export interface MethodCompletionOptions {
	includeUnsafeMethods: boolean;
}

const methodAfterHash = /(->\s*)?#([\w.]*)$/;
const afterPipe = /->\s*$/;
const namespaceQualifierEnd = /#[\w.]*\.$/;

/**
 * Determines whether the text before the cursor ends with a namespace and the dot after it (e.g. "#acme." or
 * "#acme.orders."), where the methods in that namespace are offered.
 */
export function isAfterNamespaceQualifier(textBeforeCursor: string): boolean {
	return namespaceQualifierEnd.test(textBeforeCursor);
}

const targetDisplayNames: Record<MethodTarget, string> = {
	propertyName: 'Property name',
	propertyValue: 'Property value',
	statementBlock: 'Statement',
	matchBlock: 'Match case'
};

/**
 * Gets the library method completions for the given expression context, or undefined when the cursor is not at a
 * position where a method name is being written (i.e. after "#" or after the "->" pipe operator).
 */
export function getMethodCompletions(
	context: ExpressionContext,
	methods: readonly LibraryMethod[],
	options: MethodCompletionOptions): MethodCompletion[] | undefined {

	const scope = getCompletionScope(context);

	if (!scope) {
		return undefined;
	}

	const { qualifier, isPiped, isAfterPipeOnly, replaceLength } = scope;

	// Once a namespace is being typed, up to its last dot (e.g. the "acme" of "#acme.sh"), only the methods directly in it
	// are offered, by their qualified names (a namespace within it is offered as a namespace to choose next). Otherwise,
	// methods are offered by their names alone, so a method in a namespace is only offered when its name alone calls it.
	return getAvailableMethods(methods, context, isPiped, options)
		.filter(x => qualifier !== undefined
			? x.namespace !== undefined && `${x.namespace}.` === qualifier
			: !x.namespace || resolveMethod(methods, x.name) === x)
		.map(x => {
			const name = qualifier !== undefined ? getQualifiedName(x) : x.name;

			return {
				method: x,
				name,
				snippet: buildSnippet(x, name, context.target, isPiped, isAfterPipeOnly),
				replaceLength,
				isPiped
			};
		});
}

export interface NamespaceCompletion {
	/**
	 * The namespace offered, as it's inserted (e.g. "acme" where no namespace is being typed, or "acme.orders" after
	 * "#acme."): a root namespace, or one directly within the namespace being typed.
	 */
	namespace: string;
	/** The text to insert: the namespace and the dot after it, so that the namespaces and methods within it come next. */
	insertText: string;
	/** The number of characters before the cursor that the insert text replaces (the partially typed name). */
	replaceLength: number;
	/** The number of methods that can be called here in the namespace, including those in namespaces within it. */
	methodCount: number;
}

/**
 * Gets the namespaces of custom methods to offer alongside the method completions for the given expression context,
 * so the namespaces in use can be seen and chosen one level at a time: the root namespaces (e.g. "acme") where no
 * namespace is being typed, or the namespaces directly within the one being typed (e.g. "acme.orders" after "#acme.").
 * Only namespaces with a method that can be called here are offered. Undefined when the cursor is not at a position
 * where a method name is being written.
 */
export function getNamespaceCompletions(
	context: ExpressionContext,
	methods: readonly LibraryMethod[],
	options: MethodCompletionOptions): NamespaceCompletion[] | undefined {

	const scope = getCompletionScope(context);

	if (!scope) {
		return undefined;
	}

	const { qualifier = '', isPiped, isAfterPipeOnly, replaceLength } = scope;
	const counts = new Map<string, number>();

	for (const method of getAvailableMethods(methods, context, isPiped, options)) {
		const namespace = method.namespace;

		// A namespace within the one being typed (or any namespace, when none is), named down to its next level.
		if (namespace && `${namespace}.`.startsWith(qualifier) && namespace.length >= qualifier.length) {
			const next = namespace.slice(qualifier.length).split('.')[0];
			const offered = qualifier + next;

			counts.set(offered, (counts.get(offered) ?? 0) + 1);
		}
	}

	return [...counts].map(([namespace, methodCount]) => ({
		namespace,
		insertText: `${isAfterPipeOnly ? '#' : ''}${namespace}.`,
		replaceLength,
		methodCount
	}));
}

interface CompletionScope {
	/** The namespace being typed and the dot after it (e.g. "acme." for "#acme.sh"), when one is. */
	qualifier: string | undefined;
	isPiped: boolean;
	/** Whether only the pipe operator has been typed, without the "#" of the method name. */
	isAfterPipeOnly: boolean;
	replaceLength: number;
}

function getCompletionScope(context: ExpressionContext): CompletionScope | undefined {
	const afterHash = methodAfterHash.exec(context.textBeforeCursor);
	const isAfterPipeOnly = !afterHash && afterPipe.test(context.textBeforeCursor);

	if (!afterHash && !isAfterPipeOnly) {
		return undefined;
	}

	const typedName = afterHash?.[2] ?? '';

	return {
		qualifier: typedName.includes('.') ? typedName.slice(0, typedName.lastIndexOf('.') + 1) : undefined,
		isPiped: isAfterPipeOnly || afterHash?.[1] !== undefined,
		isAfterPipeOnly,
		replaceLength: typedName.length
	};
}

function getAvailableMethods(
	methods: readonly LibraryMethod[],
	context: ExpressionContext,
	isPiped: boolean,
	options: MethodCompletionOptions): LibraryMethod[] {

	return methods
		.filter(x => options.includeUnsafeMethods || !x.isUnsafe)
		.filter(x => isValidAt(x, context.target, isPiped));
}

export interface SignatureOptions {
	/**
	 * Whether to show the types each parameter accepts, when known (e.g. "value: string | number"), and the return
	 * types after the parameters (e.g. "): string").
	 */
	withTypes?: boolean;
}

/**
 * Formats a method's signature for display, e.g. "orderBy(value, @x: lambda?)", or with types,
 * "padStart(value: string | number, length: integer, padding?: string | number): string". Lambdas are shown with the variables they bind,
 * so a two-parameter lambda appears as e.g. "@acc;@current: lambda".
 */
export function formatSignature(method: LibraryMethod, isPiped = false, options: SignatureOptions = {}): string {
	const returnTypes = options.withTypes ? formatJoltTypes(method.returnTypes) ?? method.returnType : undefined;
	const returnType = returnTypes ? `: ${returnTypes}` : '';

	return `${method.name}(${formatParameters(method, isPiped, options).join(', ')})${returnType}`;
}

/**
 * Formats each of a method's parameters as they appear in its signature (see formatSignature), leaving out the
 * first parameter when the method is piped, as the pipe supplies it.
 */
export function formatParameters(method: LibraryMethod, isPiped = false, options: SignatureOptions = {}): string[] {
	return method.parameters
		.slice(isPiped ? 1 : 0)
		.map(x => {
			const variables = x.kind === 'lambda' ? `${getLambdaVariables(x).map(name => '@' + name).join(';')}: ` : '';
			const types = options.withTypes ? formatJoltTypes(x.acceptedTypes) : undefined;

			return `${x.isVariadic ? '...' : ''}${variables}${x.name}${x.isOptional ? '?' : ''}${types ? `: ${types}` : ''}`;
		});
}

function getLambdaVariables(parameter: LibraryParameter): string[] {
	return parameter.lambdaVariables?.length ? parameter.lambdaVariables : ['x'];
}

/**
 * Formats a method's documentation as Markdown.
 */
export function formatDocumentation(method: LibraryMethod): string {
	const namespace = method.namespace ? `${method.namespace}.` : '';
	const sections = ['```\n#' + namespace + formatSignature(method, false, { withTypes: true }) + '\n```'];

	if (method.description) {
		sections.push(method.description);
	}

	if (method.namespace) {
		sections.push(`*Namespace:* \`${method.namespace}\` (called as \`#${getQualifiedName(method)}\`, or as \`#${method.name}\` when no other method has that name)`);
	}

	if (method.example) {
		sections.push(`*Example:* \`${method.example}\``);
	}

	sections.push(`*Valid on:* ${method.validOn.map(x => targetDisplayNames[x]).join(', ')}`);

	if (method.isUnsafe) {
		sections.push('**Unsafe:** only available when the host application explicitly enables unsafe methods.');
	}

	// The standard library may differ between Jolt versions, so it is clear which one this documentation describes.
	sections.push(method.source ? `*Defined in:* \`${method.source}\`` : `*Defined in:* Jolt ${libraryVersion} standard library`);

	return sections.join('\n\n');
}

function isValidAt(method: LibraryMethod, target: MethodTarget, isPiped: boolean): boolean {
	if (isPiped && !canBePiped(method)) {
		return false;
	}

	// Match arms (#is, #given, #default) are also marked as valid on property names, but only within a match case list.
	if (target === 'propertyName' && method.validOn.includes('matchBlock')) {
		return false;
	}

	return method.validOn.includes(target);
}

function canBePiped(method: LibraryMethod): boolean {
	const first = method.parameters[0];

	return first !== undefined && (first.kind === 'value' || first.kind === 'string' || first.kind === 'object');
}

function buildSnippet(method: LibraryMethod, name: string, target: MethodTarget, isPiped: boolean, includeHash: boolean): string {
	let tabStop = 1;

	const placeholder = (text: string) => `\${${tabStop++}:${escapeSnippetText(text)}}`;

	const args = method.parameters
		.slice(isPiped ? 1 : 0)
		.filter(x => !x.isOptional)
		.map(x => formatArgument(x, placeholder))
		.join(', ');

	let snippet = `${includeHash ? '#' : ''}${name}(${args})`;

	if (method.isValueGenerator && target === 'propertyName') {
		snippet += ` into '${placeholder('name')}'`;
	}

	return snippet + '$0';
}

function formatArgument(parameter: LibraryParameter, placeholder: (text: string) => string): string {
	switch (parameter.kind) {
		case 'lambda':
			return `${getLambdaVariables(parameter).map(x => placeholder('@' + x)).join(';')}: ${placeholder('expression')}`;
		case 'enumeration':
			return `${placeholder('@x')} in ${placeholder('$.path')}`;
		case 'variableAlias':
			return `${placeholder('$.path')} as ${placeholder('@x')}`;
		case 'rangeVariable':
			return placeholder('@x');
		case 'variablePath':
			return placeholder('@x.path');
		case 'range':
			return `${placeholder('start')}..${placeholder('end')}`;
		default:
			return placeholder(parameter.name);
	}
}

function escapeSnippetText(text: string): string {
	return text.replace(/[\\$}]/g, '\\$&');
}
