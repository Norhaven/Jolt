import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { formatValidationSummary } from '../language/workspaceValidation';

test('no transformers to validate', () => {
	assert.equal(formatValidationSummary([]), 'There are no Jolt transformers (*.jolt.json or *.jolt.jsonc files) in the workspace to validate.');
});

test('no problems found', () => {
	assert.equal(formatValidationSummary([{ errors: 0, warnings: 0 }]), 'Validated 1 Jolt transformer, and found no problems.');
	assert.equal(formatValidationSummary([{ errors: 0, warnings: 0 }, { errors: 0, warnings: 0 }]), 'Validated 2 Jolt transformers, and found no problems.');
});

test('counts the errors, warnings, and files with problems', () => {
	assert.equal(
		formatValidationSummary([{ errors: 2, warnings: 1 }, { errors: 1, warnings: 0 }, { errors: 0, warnings: 0 }]),
		'Validated 3 Jolt transformers: 3 errors and 1 warning in 2 files.');
});

test('leaves out a kind of problem that was not found', () => {
	assert.equal(formatValidationSummary([{ errors: 1, warnings: 0 }]), 'Validated 1 Jolt transformer: 1 error in 1 file.');
	assert.equal(formatValidationSummary([{ errors: 0, warnings: 2 }, { errors: 0, warnings: 0 }]), 'Validated 2 Jolt transformers: 2 warnings in 1 file.');
});
