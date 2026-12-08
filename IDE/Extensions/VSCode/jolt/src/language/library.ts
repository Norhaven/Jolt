import manifest from '../data/library-methods.json';

/** A position within a transformer where a library method may be used (mirrors LibraryMethodTarget in Jolt). */
export type MethodTarget = 'propertyName' | 'propertyValue' | 'statementBlock' | 'matchBlock';

/** How a parameter is written in a transformer, derived from the parameter's type in the Jolt library. */
export type ParameterKind =
	| 'value'
	| 'string'
	| 'object'
	| 'expression'
	| 'lambda'
	| 'range'
	| 'rangeVariable'
	| 'variablePath'
	| 'enumeration'
	| 'variableAlias';

/**
 * A type of value that a parameter accepts or a method returns (mirrors the JoltTypes flags in Jolt, in camel case). A
 * combination that JoltTypes names (e.g. "number" for integers and decimals) is given as that combination.
 */
export type JoltType =
	| 'string'
	| 'integer'
	| 'decimal'
	| 'number'
	| 'boolean'
	| 'array'
	| 'object'
	| 'null'
	| 'dateTimeString'
	| 'groupedArray'
	| 'any'
	| 'anyOrNull'
	| 'stringType'
	| 'integerType'
	| 'decimalType'
	| 'booleanType'
	| 'nullType'
	| 'objectType'
	| 'arrayType'
	| 'anyType'
	| 'regex';

/**
 * Formats the types of value a parameter accepts or a method returns for a signature, separated by " | " (e.g.
 * "string | number"), or undefined when they aren't known. "anyOrNull" is given as "any | null", and any other type (including one from a
 * newer Jolt) as it's named.
 */
export function formatJoltTypes(types: readonly string[] | undefined): string | undefined {
	if (!types?.length) {
		return undefined;
	}

	return types.flatMap(x => x === 'anyOrNull' ? ['any', 'null'] : [x]).join(' | ');
}

export interface LibraryParameter {
	name: string;
	kind: ParameterKind;
	/**
	 * For a lambda, the names of the variables it binds, in order and without the leading "@" (e.g. ["acc", "current"]).
	 * The count is the lambda's arity. When absent, a lambda is assumed to bind a single variable.
	 */
	lambdaVariables?: string[];
	/**
	 * The types of value the parameter accepts, when known (e.g. ["string", "number"]). The standard library gives
	 * these for each method's first parameter.
	 */
	acceptedTypes?: JoltType[];
	isOptional: boolean;
	isVariadic: boolean;
	isLazy: boolean;
}

export interface LibraryMethod {
	name: string;
	/**
	 * The namespace that a custom method is scoped to (e.g. "acme" or "acme.orders"), when it's in one. Standard library
	 * methods are never in a namespace.
	 */
	namespace?: string;
	description?: string;
	example?: string;
	validOn: MethodTarget[];
	isValueGenerator: boolean;
	isUnsafe: boolean;
	/**
	 * The types of value the method returns, when known (e.g. ["string", "array"]). The standard library gives these
	 * for each method.
	 */
	returnTypes?: JoltType[];
	/**
	 * A custom method's return type as its methods file gives it (e.g. "ReversedString"), shown when there are no
	 * returnTypes. Not set for the standard library.
	 */
	returnType?: string;
	parameters: LibraryParameter[];
	/** Where a custom method was defined (e.g. a .jolt/methods.json path), or undefined for the standard library. */
	source?: string;
	/** The location of a custom method's name within the file that defines it, or undefined for the standard library. */
	definition?: SourceLocation;
}

/** A range of a file, with zero-based lines and characters. */
export interface SourceLocation {
	/** The file, identified by the same opaque path (e.g. a URI string) used to read it. */
	path: string;
	start: { line: number; character: number };
	end: { line: number; character: number };
}

/**
 * The Jolt standard library, generated from the Jolt assembly by IDE/Tools/Jolt.LanguageMetadata.
 */
export const libraryMethods: readonly LibraryMethod[] = manifest.methods as LibraryMethod[];

/**
 * The version of Jolt that the standard library was generated from, which is also the version that the bundled
 * language server validates with, as both are built from the same source when the extension is packaged.
 */
export const libraryVersion: string = manifest.joltVersion;

/** A namespace: one or more names of letters and digits, separated by dots (e.g. "acme" or "acme.orders"). */
export const namespacePattern = /^[\p{L}\p{Nd}]+(?:\.[\p{L}\p{Nd}]+)*$/u;

/**
 * Gets the name that always calls a method: its name qualified by its namespace (e.g. "acme.reverse"), or just its
 * name when it isn't in one.
 */
export function getQualifiedName(method: Pick<LibraryMethod, 'name' | 'namespace'>): string {
	return method.namespace ? `${method.namespace}.${method.name}` : method.name;
}

/**
 * Finds the method that a call by the given name (without the leading "#") calls, as Jolt resolves it. A qualified
 * name (e.g. "acme.reverse") calls the method in that namespace. A name alone calls a standard library method first,
 * then a custom method outside of any namespace, and then a method in a namespace, but only when just one namespace
 * has a method with that name.
 */
export function resolveMethod(methods: readonly LibraryMethod[], name: string): LibraryMethod | undefined {
	const named = methods.filter(x => x.name === name);

	return named.find(x => x.source === undefined)
		?? named.find(x => !x.namespace)
		?? (named.length === 1 ? named[0] : undefined)
		?? (name.includes('.') ? methods.find(x => x.namespace && getQualifiedName(x) === name) : undefined);
}

/**
 * Gets the namespaced methods that a call by the given name alone could mean, when it calls none of them because just
 * the name doesn't say which (it's in more than one namespace), or because a standard library method or a custom method
 * outside of any namespace has the name.
 */
export function getShadowedNamespacedMethods(methods: readonly LibraryMethod[], name: string): LibraryMethod[] {
	const resolved = resolveMethod(methods, name);

	return methods.filter(x => x.namespace && x.name === name && x !== resolved);
}

