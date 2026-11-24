import { getAllMethodReferences } from './hover';
import { LibraryMethod } from './library';
import { getAllVariableReferences, VariableKind } from './variables';

/**
 * The semantic token types that transformers use, in legend order. Each is mapped back to the grammar's own scope in
 * package.json ("semanticTokenScopes"), so that themes without semantic token colors look as they do without them.
 */
export const tokenTypes = ['function', 'keyword', 'variable', 'parameter'] as const;

/** The semantic token modifiers that transformers use, in legend order. "unsafe" is contributed in package.json. */
export const tokenModifiers = ['declaration', 'defaultLibrary', 'unsafe'] as const;

export type TokenType = typeof tokenTypes[number];
export type TokenModifier = typeof tokenModifiers[number];

export interface SemanticToken {
	/** The document offset of the token's start, including a leading "#" or "@". */
	start: number;
	/** The document offset just past the token's end. */
	end: number;
	type: TokenType;
	modifiers: TokenModifier[];
}

/**
 * The library methods that are colored as control statements, matching the grammar's "method-name" keywords.
 */
const controlStatements: ReadonlySet<string> = new Set(['foreach', 'using', 'match', 'includeIf', 'nameOf', 'is', 'given', 'default', 'if', 'try', 'when']);

const variableTypes: Record<VariableKind, TokenType> = {
	declared: 'variable',
	params: 'variable',
	bound: 'parameter',
	lambdaParameter: 'parameter'
};

/**
 * Gets the semantic tokens of a transformer document, in document order: its method references, given the methods
 * available to it (standard library methods first, as Jolt prefers them), and its variable references.
 *
 * Only what is known to be correct is reported, and the grammar's coloring is left in place for the rest: method
 * names that aren't available (which validation reports, or which may be custom methods that the extension doesn't
 * know about) and references to variables that aren't in scope.
 */
export function getSemanticTokens(text: string, methods: readonly LibraryMethod[]): SemanticToken[] {
	const tokens: SemanticToken[] = [];
	const methodsByName = new Map<string, LibraryMethod>();

	for (const method of methods) {
		if (!methodsByName.has(method.name)) {
			methodsByName.set(method.name, method);
		}
	}

	for (const reference of getAllMethodReferences(text)) {
		const method = methodsByName.get(reference.name);

		if (method) {
			tokens.push({ start: reference.start, end: reference.end, ...getMethodToken(method) });
		}
	}

	for (const reference of getAllVariableReferences(text)) {
		const binding = reference.binding;

		if (!binding) {
			continue;
		}

		const modifiers: TokenModifier[] = [];

		if (binding.declaration?.start === reference.span.start) {
			modifiers.push('declaration');
		}

		if (binding.kind === 'params') {
			modifiers.push('defaultLibrary');
		}

		// The "@" is part of the token, so that it is colored with the name as it is by the grammar.
		tokens.push({ start: reference.span.start - 1, end: reference.span.end, type: variableTypes[binding.kind], modifiers });
	}

	return tokens.sort((a, b) => a.start - b.start);
}

function getMethodToken(method: LibraryMethod): Pick<SemanticToken, 'type' | 'modifiers'> {
	// Custom methods have the source that defined them.
	if (method.source !== undefined) {
		return { type: 'function', modifiers: [] };
	}

	if (controlStatements.has(method.name)) {
		return { type: 'keyword', modifiers: [] };
	}

	return { type: 'function', modifiers: method.isUnsafe ? ['defaultLibrary', 'unsafe'] : ['defaultLibrary'] };
}
