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
