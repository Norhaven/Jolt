import { getAllMethodReferences, getMethodReferenceAt, MethodReference } from './hover';
import { getQualifiedName, getShadowedNamespacedMethods, LibraryMethod, resolveMethod } from './library';

/** A replacement of the text between two document offsets. */
export interface TextReplacement {
	start: number;
	end: number;
	text: string;
}

/** A change to how calls name a method in a namespace: adding its namespace, or removing it. */
export interface QualificationFix {
	title: string;
	replacements: TextReplacement[];
	/** Whether the fix changes which method is called, rather than just how the same method is named. */
	changesMethod: boolean;
}

/**
 * Gets the fixes that add or remove the namespace of the method call at the given document offset, for this call and
 * for every call in the document that names the method the same way:
 *
 * - A call by name alone (e.g. "#shout") to a method in a namespace can be qualified (e.g. "#acme.shout").
 * - A qualified call (e.g. "#acme.shout") can have its namespace removed, when the name alone calls the same method.
 * - A call by name alone that calls another method (a standard library method, or a custom method outside of any
 *   namespace), or that doesn't say which namespace it means, can be changed to call a method in a namespace instead.
 */
export function getQualificationFixes(text: string, offset: number, methods: readonly LibraryMethod[]): QualificationFix[] {
	const reference = getMethodReferenceAt(text, offset);

	if (!reference) {
		return [];
	}

	const sameName = getAllMethodReferences(text).filter(x => x.name === reference.name);
	const fixes: QualificationFix[] = [];
	const add = (title: string, newName: string, changesMethod: boolean) => {
		fixes.push({ title, replacements: [rename(reference, newName)], changesMethod });

		if (sameName.length > 1) {
			fixes.push({ title: `${title} in all ${sameName.length} calls in this file`, replacements: sameName.map(x => rename(x, newName)), changesMethod });
		}
	};

	const resolved = resolveMethod(methods, reference.name);

	if (reference.name.includes('.')) {
		if (resolved?.namespace && resolveMethod(methods, resolved.name) === resolved) {
			add(`Remove the namespace: call as '#${resolved.name}'`, resolved.name, false);
		}

		return fixes;
	}

	if (resolved?.namespace) {
		add(`Qualify with its namespace: call as '#${getQualifiedName(resolved)}'`, getQualifiedName(resolved), false);
	}

	for (const method of getShadowedNamespacedMethods(methods, reference.name)) {
		const qualified = getQualifiedName(method);
		const instead = !resolved ? '' : resolved.source === undefined ? ' instead of the standard library method' : ' instead of the method outside of any namespace';

		add(`Call '#${qualified}'${instead}`, qualified, true);
	}

	return fixes;
}

function rename(reference: MethodReference, newName: string): TextReplacement {
	return { start: reference.end - reference.name.length, end: reference.end, text: newName };
}
