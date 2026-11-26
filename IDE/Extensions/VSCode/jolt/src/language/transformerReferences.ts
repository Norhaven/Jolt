import { Node, findNodeAtOffset, parseTree } from 'jsonc-parser';
import { forEachOutsideLiterals, getStringContent, getStringContentStart } from './context';

/** A transformer named by a #transformWith call, e.g. 'address' in #transformWith($.address, 'address'). */
export interface TransformerReference {
	/** The transformer's name, as registered with the host application. */
	name: string;
	/** The document offset of the name, within its quotes. */
	start: number;
	/** The document offset just past the name. */
	end: number;
}

const call = /#transformWith\s*\(/y;
const pipedCall = /->\s*#?transformWith\s*\(/y;
const nameLiteral = /^(\s*)'([^'\\]+)'\s*$/;

/**
 * Finds the transformer names given to #transformWith calls within a transformer document, in the order that they
 * appear. Only names written as string literals are found, since others aren't known until the transformer runs.
 */
export function getAllTransformerReferences(text: string): TransformerReference[] {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const references: TransformerReference[] = [];

	const visit = (node: Node) => {
		if (node.type === 'string') {
			references.push(...findReferences(text, node));
		}

		node.children?.forEach(visit);
	};

	if (root) {
		visit(root);
	}

	return references;
}

/**
 * Finds the transformer name given to a #transformWith call that spans the given offset of a transformer document.
 */
export function getTransformerReferenceAt(text: string, offset: number): TransformerReference | undefined {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const node = root && findNodeAtOffset(root, offset, true);

	if (node?.type !== 'string') {
		return undefined;
	}

	return findReferences(text, node).find(x => offset >= x.start && offset <= x.end);
}

function findReferences(text: string, node: Node): TransformerReference[] {
	const content = getStringContent(text, node);
	const contentStart = getStringContentStart(node);
	const references: TransformerReference[] = [];

	forEachOutsideLiterals(content, i => {
		const pattern = content[i] === '#' ? call : content[i] === '-' ? pipedCall : undefined;

		if (!pattern) {
			return;
		}

		pattern.lastIndex = i;

		const match = pattern.exec(content);

		if (!match) {
			return;
		}

		const argumentsStart = i + match[0].length;
		// A piped value is the first argument, so the name comes first in the parentheses.
		const name = readArgument(content, argumentsStart, pattern === pipedCall ? 0 : 1);

		if (name) {
			const literal = nameLiteral.exec(content.slice(name.start, name.end));

			if (literal) {
				// Just past the leading whitespace and the opening quote.
				const start = contentStart + name.start + literal[1].length + 1;

				references.push({ name: literal[2], start, end: start + literal[2].length });
			}
		}

		return argumentsStart - 1;
	});

	return references;
}

/**
 * Finds an argument of a call, given the index just past its opening parenthesis, as the span of its text within the
 * expression. The call may not be finished, e.g. while it's being typed.
 */
function readArgument(expression: string, start: number, index: number): { start: number; end: number } | undefined {
	const inside = expression.slice(start);
	const separators: number[] = [];
	let depth = 0;
	let close = inside.length;

	forEachOutsideLiterals(inside, i => {
		const current = inside[i];

		if (current === '(' || current === '[' || current === '{') {
			depth++;
		} else if (current === ')' || current === ']' || current === '}') {
			if (depth === 0) {
				close = i;
				return inside.length;
			}

			depth--;
		} else if (current === ',' && depth === 0) {
			separators.push(i);
		}
	});

	const boundaries = [-1, ...separators, close];

	if (index + 1 >= boundaries.length) {
		return undefined;
	}

	return { start: start + boundaries[index] + 1, end: start + boundaries[index + 1] };
}
