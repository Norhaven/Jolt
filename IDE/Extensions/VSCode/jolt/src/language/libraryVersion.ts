/** The NuGet package (and assembly) name of the Jolt library. */
export const joltPackageName = 'Jolt';

/** The files that can say which version of a NuGet package a .NET project uses. */
export const projectFileGlob = '**/{*.csproj,*.fsproj,*.vbproj,Directory.Packages.props,Directory.Build.props,Directory.Build.targets,packages.config}';

/** The folders that project files aren't looked for in (build output, packages, and source control). */
const excludedFolders = new Set(['node_modules', 'bin', 'obj']);

/**
 * Gets whether a new folder, given by its path relative to the workspace folder, might have project files written in
 * it, which a file watcher can miss when they're written straight away (e.g. by "dotnet new console -o App"). Build
 * output, packages, and hidden folders (e.g. ".git" or ".vs") are left out, as they're often created and never have
 * the projects.
 */
export function mayHoldProjects(relativePath: string): boolean {
	const segments = relativePath.split(/[\\/]/).filter(x => x.length > 0);

	return segments.length > 0 && !segments.some(x => excludedFolders.has(x.toLowerCase()) || x.startsWith('.'));
}

/** A reference to the Jolt package in a project file, with the version as written (e.g. "3.0.0" or "$(JoltVersion)"). */
export interface PackageReference {
	version: string;
	/** The offset of the version in the file. */
	offset: number;
}

const referenceElement = /<(PackageReference|PackageVersion)\b([^>]*?)(\/?)>/gi;
const packagesConfigElement = /<package\b([^>]*?)\/?>/gi;
const attribute = (name: string) => new RegExp(`\\b${name}\\s*=\\s*(["'])(.*?)\\1`, 'i');

/**
 * Finds the versions of the Jolt package that a project file refers to: in a PackageReference (with a Version attribute
 * or element), a central PackageVersion (in Directory.Packages.props), or a packages.config package.
 */
export function findJoltReferences(fileName: string, text: string): PackageReference[] {
	const references: PackageReference[] = [];
	const add = (version: string | undefined, offset: number) => {
		if (version?.trim()) {
			references.push({ version: version.trim(), offset });
		}
	};

	if (fileName.toLowerCase() === 'packages.config') {
		for (const match of text.matchAll(packagesConfigElement)) {
			const attributes = match[1];

			if (attribute('id').exec(attributes)?.[2].toLowerCase() === joltPackageName.toLowerCase()) {
				const version = attribute('version').exec(attributes);

				add(version?.[2], match.index + match[0].indexOf(attributes) + (version?.index ?? 0));
			}
		}

		return references;
	}

	for (const match of text.matchAll(referenceElement)) {
		const attributes = match[2];
		const name = attribute('Include').exec(attributes)?.[2] ?? attribute('Update').exec(attributes)?.[2];

		if (name?.trim().toLowerCase() !== joltPackageName.toLowerCase()) {
			continue;
		}

		const versionAttribute = attribute('Version').exec(attributes);

		if (versionAttribute) {
			add(versionAttribute[2], match.index + match[0].indexOf(attributes) + versionAttribute.index);
		} else if (match[3] !== '/') {
			// The version may be in an element within the reference, e.g. <Version>3.0.0</Version>.
			const end = text.indexOf(`</${match[1]}`, match.index);
			const body = text.slice(match.index + match[0].length, end < 0 ? undefined : end);
			const element = /<Version>\s*([^<]*?)\s*<\/Version>/i.exec(body);

			if (element) {
				add(element[1], match.index + match[0].length + element.index);
			}
		}
	}

	return references;
}

/**
 * Reads a plain version (e.g. "3.0.0", "3.1" or "3.1.0-beta.2") as its major, minor, and patch numbers, or gives
 * undefined for a version that isn't a single version, such as a property ("$(JoltVersion)"), range, or wildcard.
 */
export function parseVersion(version: string): [number, number, number] | undefined {
	const match = /^\s*v?(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?\s*$/.exec(version);

	return match ? [Number(match[1]), Number(match[2] ?? 0), Number(match[3] ?? 0)] : undefined;
}

/** Whether two versions are the same, when both are plain versions (so "3.0" is "3.0.0"). */
export function isSameVersion(a: string, b: string): boolean {
	const first = parseVersion(a);
	const second = parseVersion(b);

	return first !== undefined && second !== undefined && first.every((x, i) => x === second[i]);
}

/** Whether a version has the given major version, e.g. "3.1.0" for 3. */
export function hasMajorVersion(version: string, major: number): boolean {
	return parseVersion(version)?.[0] === major;
}

/**
 * Chooses the folder of a NuGet package's lib folder to load the library from, out of its target frameworks (e.g.
 * "net8.0" or "netstandard2.1"). The language server runs on .NET 8 or later, so a build for .NET 8 is preferred,
 * then the latest earlier one, then .NET Standard.
 */
export function chooseTargetFramework(frameworks: readonly string[]): string | undefined {
	const net = frameworks
		.map(x => ({ name: x, version: /^net(\d+)\.(\d+)$/i.exec(x) }))
		.filter(x => x.version && Number(x.version[1]) >= 5 && Number(x.version[1]) <= 8)
		.sort((a, b) => Number(b.version![1]) - Number(a.version![1]) || Number(b.version![2]) - Number(a.version![2]));

	if (net.length > 0) {
		return net[0].name;
	}

	return ['netstandard2.1', 'netstandard2.0'].find(x => frameworks.some(y => y.toLowerCase() === x))
		?? undefined;
}

/**
 * Gets the distinct plain versions that project files refer to, in the order that they're first found. Versions that
 * aren't plain (properties, ranges, wildcards) can't be compared, so they're left out.
 */
export function getComparableVersions(references: readonly PackageReference[]): string[] {
	const versions: string[] = [];

	for (const reference of references) {
		if (parseVersion(reference.version) && !versions.some(x => isSameVersion(x, reference.version))) {
			versions.push(reference.version);
		}
	}

	return versions;
}
