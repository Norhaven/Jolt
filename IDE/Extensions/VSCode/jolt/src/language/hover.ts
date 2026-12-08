import { Node, findNodeAtOffset, parseTree } from 'jsonc-parser';
import { forEachOutsideLiterals, getStringContent, getStringContentStart } from './context';

export interface MethodReference {
	/** The method name, without the leading "#", qualified by its namespace when it's written that way (e.g. "acme.reverse"). */
	name: string;
	/** The document offset of the leading "#", or of the name when a piped method is written without one. */
	start: number;
	/** The document offset just past the end of the method name. */
	end: number;
}

// A method in a namespace may be called by its qualified name (e.g. "#acme.reverse"), which is the whole reference.
const methodReference = /#([A-Za-z_]\w*(?:\.\w+)*)/y;
// A piped method may leave out its "#" (e.g. "->toUpperCase()"). With one (e.g. "->#toUpperCase()"), the above finds it.
const pipedMethodReference = /->\s*([A-Za-z_]\w*(?:\.\w+)*)/y;

/**
 * Finds the method reference (e.g. "#valueOf") that spans the given offset of a transformer document, if any. Method
 * references are only found within Jolt expressions (JSON strings), and not within their string literals.
 */
export function getMethodReferenceAt(text: string, offset: number): MethodReference | undefined {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const node = root && findNodeAtOffset(root, offset, true);

	if (node?.type !== 'string') {
		return undefined;
	}

	return findMethodReferences(text, node).find(x => offset >= x.start && offset <= x.end);
}

/**
 * Gets every method reference within a transformer document, in the order that they appear.
 */
export function getAllMethodReferences(text: string): MethodReference[] {
	const root = parseTree(text, [], { allowTrailingComma: true });
	const references: MethodReference[] = [];

	const visit = (node: Node) => {
		if (node.type === 'string') {
			references.push(...findMethodReferences(text, node));
		}

		node.children?.forEach(visit);
	};

	if (root) {
		visit(root);
	}

	return references;
}

/**
 * Finds the method references in a string, outside of its string literals.
 */
function findMethodReferences(text: string, node: Node): MethodReference[] {
	const content = getStringContent(text, node);
	const contentStart = getStringContentStart(node);
	const references: MethodReference[] = [];

	forEachOutsideLiterals(content, i => {
		const pattern = content[i] === '#' ? methodReference : content[i] === '-' ? pipedMethodReference : undefined;

		if (!pattern) {
			return;
		}

		pattern.lastIndex = i;
		const match = pattern.exec(content);

		if (!match) {
			return;
		}

		const end = contentStart + i + match[0].length;

		references.push({ name: match[1], start: end - match[1].length - (pattern === methodReference ? 1 : 0), end });

		return i + match[0].length - 1;
	});

	return references;
}
