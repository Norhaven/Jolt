import { ExpressionContext } from './context';
import { formatJoltTypes, getQualifiedName, LibraryMethod, LibraryParameter, libraryVersion, MethodTarget, resolveMethod } from './library';

export interface MethodCompletion {
	method: LibraryMethod;
	/**
	 * The name that the snippet calls the method by: its name alone, or its qualified name (e.g. "acme.reverse") when
	 * it's in a namespace and its name alone calls another method or doesn't say which, or a namespace is being typed.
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

	const afterHash = methodAfterHash.exec(context.textBeforeCursor);
	const isAfterPipeOnly = !afterHash && afterPipe.test(context.textBeforeCursor);

	if (!afterHash && !isAfterPipeOnly) {
		return undefined;
	}

	const isPiped = isAfterPipeOnly || afterHash?.[1] !== undefined;

	// Once a namespace is being typed (e.g. "#acme."), only methods in a namespace are offered, by their qualified names.
	const isQualified = afterHash?.[2].includes('.') === true;

	return methods
		.filter(x => options.includeUnsafeMethods || !x.isUnsafe)
		.filter(x => isValidAt(x, context.target, isPiped))
		.filter(x => !isQualified || x.namespace)
		.map(x => {
			const name = isQualified || (x.namespace && resolveMethod(methods, x.name) !== x) ? getQualifiedName(x) : x.name;

			return {
				method: x,
				name,
				snippet: buildSnippet(x, name, context.target, isPiped, isAfterPipeOnly),
				replaceLength: afterHash?.[2].length ?? 0,
				isPiped
			};
		});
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
