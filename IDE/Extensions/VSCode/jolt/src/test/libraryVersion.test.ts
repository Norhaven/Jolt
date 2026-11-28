import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import {
	chooseTargetFramework,
	findJoltReferences,
	getComparableVersions,
	hasMajorVersion,
	isSameVersion,
	mayHoldProjects,
	parseVersion
} from '../language/libraryVersion';

test('a new folder is looked in for projects unless it is build output, packages, or hidden', () => {
	assert.equal(mayHoldProjects('App'), true);
	assert.equal(mayHoldProjects('src/App.Core'), true);
	assert.equal(mayHoldProjects('src\\Bin.Tools'), true);
	assert.equal(mayHoldProjects('App/bin'), false);
	assert.equal(mayHoldProjects('App/obj/Debug'), false);
	assert.equal(mayHoldProjects('App/Bin/Release'), false);
	assert.equal(mayHoldProjects('node_modules/x'), false);
	assert.equal(mayHoldProjects('.git/objects'), false);
	assert.equal(mayHoldProjects('.jolt/Transformer'), false);
	assert.equal(mayHoldProjects(''), false);
});

const versionsIn = (fileName: string, text: string) => findJoltReferences(fileName, text).map(x => x.version);

test('finds the Jolt package references in a project file', () => {
	const project = [
		'<Project Sdk="Microsoft.NET.Sdk">',
		'  <ItemGroup>',
		'    <PackageReference Include="Jolt" Version="3.0.0" />',
		'    <PackageReference Include="Jolt.Json.DotNet" Version="3.0.0" />',
		'    <PackageReference Include="jolt" Version=\'3.1.0-beta.1\'/>',
		'    <PackageReference Include="Jolt">',
		'      <Version>2.5.0</Version>',
		'    </PackageReference>',
		'    <PackageReference Update="Jolt" Version="$(JoltVersion)" />',
		'    <TrimmerRootAssembly Include="Jolt" />',
		'  </ItemGroup>',
		'</Project>'
	].join('\n');

	assert.deepEqual(versionsIn('App.csproj', project), ['3.0.0', '3.1.0-beta.1', '2.5.0', '$(JoltVersion)']);

	const [first] = findJoltReferences('App.csproj', project);

	assert.equal(project.slice(first.offset, first.offset + 7), 'Version');
});

test('finds central package versions, and packages.config packages', () => {
	assert.deepEqual(versionsIn('Directory.Packages.props', '<Project><ItemGroup><PackageVersion Include="Jolt" Version="3.2.0" /></ItemGroup></Project>'), ['3.2.0']);
	// With central package management, a reference has no version of its own.
	assert.deepEqual(versionsIn('App.csproj', '<PackageReference Include="Jolt" />'), []);
	assert.deepEqual(versionsIn('packages.config', '<packages><package id="Jolt" version="1.4.3" targetFramework="net48" /><package id="Other" version="1.0" /></packages>'), ['1.4.3']);
});

test('reads plain versions, and not properties, ranges, or wildcards', () => {
	assert.deepEqual(parseVersion('3.0.0'), [3, 0, 0]);
	assert.deepEqual(parseVersion('3.1'), [3, 1, 0]);
	assert.deepEqual(parseVersion('3.1.2-beta.1+abc'), [3, 1, 2]);
	assert.equal(parseVersion('$(JoltVersion)'), undefined);
	assert.equal(parseVersion('[3.0,4.0)'), undefined);
	assert.equal(parseVersion('3.*'), undefined);

	assert.ok(isSameVersion('3.0', '3.0.0'));
	assert.ok(!isSameVersion('3.0.1', '3.0.0'));
	assert.ok(!isSameVersion('$(V)', '3.0.0'));
	assert.ok(hasMajorVersion('3.4.0', 3));
	assert.ok(!hasMajorVersion('2.5.0', 3));
});

test('lists the distinct plain versions in the order found', () => {
	const references = ['3.0.0', '$(V)', '2.5.0', '3.0', '2.5.0'].map((version, offset) => ({ version, offset }));

	assert.deepEqual(getComparableVersions(references), ['3.0.0', '2.5.0']);
});

test('chooses the target framework that the language server can best load', () => {
	assert.equal(chooseTargetFramework(['netstandard2.0', 'net8.0', 'net6.0']), 'net8.0');
	assert.equal(chooseTargetFramework(['net6.0', 'net9.0', 'netstandard2.1']), 'net6.0');
	assert.equal(chooseTargetFramework(['netstandard2.0', 'netstandard2.1']), 'netstandard2.1');
	assert.equal(chooseTargetFramework(['net48']), undefined);
});
