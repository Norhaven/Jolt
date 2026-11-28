/** The problems found in one transformer by validating the workspace. */
export interface FileProblems {
	errors: number;
	warnings: number;
}

/**
 * Describes the result of validating every transformer in the workspace, e.g. "Validated 12 Jolt transformers: 3
 * errors and 1 warning in 2 files."
 */
export function formatValidationSummary(files: readonly FileProblems[]): string {
	const errors = files.reduce((total, x) => total + x.errors, 0);
	const warnings = files.reduce((total, x) => total + x.warnings, 0);
	const filesWithProblems = files.filter(x => x.errors + x.warnings > 0).length;
	const validated = `Validated ${count(files.length, 'Jolt transformer')}`;

	if (files.length === 0) {
		return 'There are no Jolt transformers (*.jolt.json or *.jolt.jsonc files) in the workspace to validate.';
	}

	if (filesWithProblems === 0) {
		return `${validated}, and found no problems.`;
	}

	const problems = [errors > 0 ? count(errors, 'error') : undefined, warnings > 0 ? count(warnings, 'warning') : undefined]
		.filter(x => x !== undefined)
		.join(' and ');

	return `${validated}: ${problems} in ${count(filesWithProblems, 'file')}.`;
}

function count(value: number, noun: string): string {
	return `${value} ${noun}${value === 1 ? '' : 's'}`;
}
