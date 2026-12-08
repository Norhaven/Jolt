import { transformerSuffix } from './preview';
import { getAllTransformerReferences } from './transformerReferences';

/** A transformer that a #transformWith call names, with its text and what's available to it, to run with the caller. */
export interface CalledTransformer {
	/** The name that #transformWith calls it by. */
	name: string;
	uri: string;
	text: string;
	/** The qualified names of the custom methods that the methods files applying to its own file list, when any do. */
	methods?: string[];
	/** The transformers that the methods files applying to its own file list, when any do. */
	transformers?: string[];
}

/** Finds and reads transformers for {@link findCalledTransformers}. URIs are opaque keys chosen by the caller. */
export interface CalledTransformerHost {
	/** Finds the files of the transformer with the given name, for the transformer that refers to it, closest first. */
	findFiles(from: string, name: string): Promise<string[]>;
	/** Reads a transformer's text, or returns undefined when it can't be read. */
	readText(uri: string): Promise<string | undefined>;
	/** Gets the custom methods and transformers that apply to a transformer, or undefined when they aren't known. */
	getContext(uri: string): Promise<{ methods?: string[]; transformers?: string[] } | undefined>;
	/** Describes a file to a person, e.g. its path relative to the workspace. */
	describe(uri: string): string;
}

export interface CalledTransformers {
	transformers: CalledTransformer[];
	/** Why some of the names can't be run, or which of several files is run for them. */
	warnings: string[];
}

/** How many transformers are followed, so that a large workspace of them can't hold up a preview. */
export const maxCalledTransformers = 50;

/**
 * Finds the transformers that a transformer's #transformWith calls name, and those that their own calls name in
 * turn, so that they can be run along with it. Only names written as string literals are followed. Jolt calls a
 * transformer by its name alone, so the first file found for a name is used for every call to it.
 */
export async function findCalledTransformers(uri: string, text: string, host: CalledTransformerHost): Promise<CalledTransformers> {
	const result: CalledTransformers = { transformers: [], warnings: [] };
	const names = new Set<string>();
	const pending = [{ uri, text }];

	for (let current = pending.shift(); current; current = pending.shift()) {
		for (const name of new Set(getAllTransformerReferences(current.text).map(x => x.name))) {
			if (name === '' || names.has(name)) {
				continue;
			}

			names.add(name);

			if (result.transformers.length >= maxCalledTransformers) {
				result.warnings.push(`Only the first ${maxCalledTransformers} transformers that #transformWith calls are run in the preview, so calls to '${name}' fail.`);
				return result;
			}

			const files = await host.findFiles(current.uri, name);

			if (files.length === 0) {
				result.warnings.push(`No file was found for the transformer '${name}', so #transformWith calls to it fail in the preview. Name its file '${name}${transformerSuffix}', or give its path in the .jolt/methods.json file that lists it, e.g. { "name": "${name}", "path": "${name}${transformerSuffix}" }.`);
				continue;
			}

			const file = files[0];

			if (files.length > 1) {
				result.warnings.push(`The transformer '${name}' could be any of ${files.map(x => host.describe(x)).join(', ')}, so the preview runs ${host.describe(file)}. Give its path in the .jolt/methods.json file that lists it to choose another.`);
			}

			const calledText = file === uri ? text : await host.readText(file);

			if (calledText === undefined) {
				result.warnings.push(`The transformer '${name}' (${host.describe(file)}) can't be read, so #transformWith calls to it fail in the preview.`);
				continue;
			}

			const context = await host.getContext(file);

			result.transformers.push({ name, uri: file, text: calledText, methods: context?.methods, transformers: context?.transformers });
			pending.push({ uri: file, text: calledText });
		}
	}

	return result;
}
