Welcome to the Jolt language extension! It helps you write, check, and try out your Jolt transformers (files using the `*.jolt.json` extension, or `*.jolt.jsonc` to [write comments](#comments) in them) without leaving the editor:

* **[Syntax coloring](#syntax-coloring)** for the Jolt expressions embedded in your JSON.
* **[Completions](#method--variable-completion)**, **[snippets](#code-snippets)**, **[hover documentation](#method-information-on-hover)**, and **[signature help](#signature-help)** for library methods, your [custom methods](#custom-method-completions), and the variables in scope.
* **[Validation](#validation)** by the Jolt library itself as you type, with **[quick fixes](#quick-fixes)** for misspelled methods and variables, and **[refactorings](#refactorings)** for pipes and variables.
* **[Live preview](#preview)** of a transformer's output for your sample input files, with mocks for your custom methods.
* **[Go to Definition, Rename, and Find All References](#variable-navigation)** for variables, plus **[formatting and the Outline view](#formatting--outline)**.

New to Jolt? Run **Jolt: New Transformer** to start with a sample transformer and its preview, or **Jolt: Get Started with Jolt** for a walkthrough of the extension (see [Getting Started](#getting-started)).

The Jolt language interpreter is written in C# and published to [NuGet](https://www.nuget.org/packages/Jolt). Please see the project's [GitHub repository](https://github.com/Norhaven/Jolt) for further information and complete documentation.

## Disambiguation

This is _not_ part of the much older and unrelated Java-based JSON transformation library, by coincidence also called Jolt.

## Getting Started

**Jolt: New Transformer** creates a transformer in the folder you choose in the Explorer (or the current file's folder, or a workspace folder), after asking for its name. It's also in **File > New File...** and the Explorer's context menu for a folder. Along with `orders.jolt.json`, it creates a sample input file in `.jolt/orders/example.input.json`, and opens the transformer with its [preview](#preview). The sample uses paths, methods, a pipe, a variable, and a `#foreach` loop, so you can change it into what you need.

The **Get Started with Jolt** walkthrough (also in **Help > Welcome**) goes through creating a transformer, previewing it, describing your application's custom methods, validating all of your transformers, writing and refactoring expressions, and matching your application's Jolt version. Each step's **Learn more** link opens its page beside the walkthrough, which is otherwise only shown when the walkthrough is wide enough for a second column.

Learn more: [Getting started](https://joltlang.com/getting-started/vscode-extension/#getting-started) on the Jolt docs site.

## Features

### Syntax Coloring

The Jolt language is embedded inside JSON strings, and editing transforms with the default JSON coloring can make it more difficult to develop and maintain. This language extension provides syntax coloring to make that easier.

Coloring also takes into account what each name refers to (semantic highlighting): custom methods from your `methods.json` files are told apart from standard library methods, and loop items, aliases, pattern captures, and lambda parameters are told apart from the variables declared with `"@name"` or `into @name`. It updates when you save a `methods.json` file, and works in any theme that supports semantic highlighting.

![Match Expression](images/match-with-test-colorization.png)

![Foreach Loop Expression](images/foreach-test-colorization.png)

Learn more: [Syntax coloring](https://joltlang.com/getting-started/vscode-extension/#syntax-coloring) on the Jolt docs site.

### Method & Variable Completion

It can be a bit difficult to know at a glance what the available Jolt Library methods are and their signatures without some help, especially when trying to understand which methods are valid in which areas of your transformer. When you type either a method start symbol `#` or a piped method symbol `->`, you will get a list of available methods with their signatures. Selecting one will provide a snippet to help get you going.

The same holds true for variables and understanding which are currently in scope for you to use and which are not. This extension also provides context-sensitive method and variable completions to help speed up your development and maintenance abilities.

Learn more: [Completions and snippets](https://joltlang.com/getting-started/vscode-extension/#completions-and-snippets) on the Jolt docs site.

### Code Snippets

In addition, some of the method and variable completions include more help, such as a `#foreach` loop along with its template, a `#using` block with its statements, a `#match` with its cases, and a variable declaration. Start a new property name with `"#` or `"@` (or type them without the quote) to see them. Choosing one replaces the property name you've started with the whole property, value included, and any commas needed to separate it from its neighbors are added for you.

![Method And Variable Completions/Snippets](images/method-and-variable-completions.gif)

Learn more: [Completions and snippets](https://joltlang.com/getting-started/vscode-extension/#completions-and-snippets) on the Jolt docs site.

### Method Information On Hover

You may forget what a particular method is for and need a quick refresher on the documented method information. It also slows down your development if you have to continually refer to the README file, so the documented definition for a given method is available when hovering over it.

Learn more: [Hover documentation](https://joltlang.com/getting-started/vscode-extension/#hover-documentation) on the Jolt docs site.

### Variable Navigation

Hovering over a variable shows what kind of variable it is (e.g. a `#foreach` loop item, a lambda parameter, or a `#match` pattern capture) and the property name or expression that declares it. **Go to Definition** (`F12`) on a variable jumps to its declaration, and on a custom method it opens the `methods.json` file that defines it.

You can also **Rename** (`F2`) a variable or **Find All References** (`Shift+F12`) to it, which cover its declaration and every reference to it, while leaving other variables that happen to share its name (such as a lambda parameter shadowing an outer variable) alone. Placing the cursor on a variable highlights its other occurrences in the same way.

Learn more: [Navigating variables](https://joltlang.com/getting-started/vscode-extension/#variables) on the Jolt docs site.

### Signature Help

While you're writing a method's arguments, its signature is shown with the current parameter highlighted, including any optional parameters that the completion snippet left out. This also works for piped methods (where the pipe supplies the first parameter) and for your custom methods. To bring it back up within a method's arguments, press `Ctrl+Space`, which also shows completions, or `Ctrl+Shift+Space` for the signature alone.

Learn more: [Signature help](https://joltlang.com/getting-started/vscode-extension/#signature-help) on the Jolt docs site.

### Comments

A transformer in a `.jolt.jsonc` file may have comments (`// ...` and `/* ... */`, as JSONC allows), which explain what its parts do without being part of the Jolt language. The Jolt library skips them when it reads a transformer. **Toggle Line Comment** (`Ctrl+/`) and **Toggle Block Comment** (`Shift+Alt+A`) add and remove them, and everything else works as it does in a `.jolt.json` file. A `.jolt.json` file is kept to strict JSON, so comments in one are reported as errors.

```jsonc
{
    // The customer's name, as the receiving system expects it.
    "name": "#valueOf($.customer.name)->#toUpperCase()" /* e.g. "ADA" */
}
```

Both kinds of file are found by name in the same way, e.g. `#transformWith($.address, 'address')` goes to `address.jolt.json` or `address.jolt.jsonc`, and their preview inputs are kept in `.jolt/address/` either way, so a folder shouldn't have both.

Preview input files may be written as JSONC too (`.input.jsonc`), and the output expected from one is saved as `.expected.jsonc`. To have **Jolt: New Transformer** and **New Input** create these JSONC files, turn on `jolt.files.createAsJsonc`.

Learn more: [Comments](https://joltlang.com/getting-started/vscode-extension/#comments) on the Jolt docs site.

### Formatting & Outline

Transformers can be formatted with **Format Document** and **Format Selection**, which lay out the JSON while leaving your Jolt expressions untouched. The Outline view and breadcrumbs show the structure of your transformer, with properties that call a method (e.g. `#foreach(...)`) or declare a variable (e.g. `@total`) marked as such.

Learn more: [Formatting and the Outline view](https://joltlang.com/getting-started/vscode-extension/#formatting-and-the-outline-view) on the Jolt docs site.

### Custom Method Completions

Finally, with a little effort you can also have completions and on-hover documentation for your custom methods. In a trusted workspace, this extension will look for a `.jolt` folder containing a `methods.json` file, starting with the current folder containing the transformer and walking back up to either the workspace root or upon finding a `methods.json` file with its `root` property set to true. All `.jolt/methods.json` files collected in this way will be merged into the overall available methods to a given transformer, with files closer to the transformer's folder overriding any previously defined methods higher up the folder hierarchy. Given this behavior, you can then structure your instance-based Jolt context types accordingly to maximize your method selection.

> IMPORTANT: This feature is unavailable in an untrusted workspace to increase security, although the rest of the extension's functionality is allowed. Make sure you are confident that your `methods.json` files are benign prior to establishing workspace trust.

As an example of a `methods.json` file, you could create one that looks like this:

![Custom Methods File](images/custom-method-file.png)

Each method may also include an optional `returnType` property with the method's C# return type (e.g. `"returnType": "OrderSummary"`), which is shown alongside its documentation in completions and on hover. Similarly, a parameter whose `kind` is `lambda` may include an optional `lambdaVariables` array naming the one or two variables it binds (e.g. `"lambdaVariables": ["acc", "current"]` for a `Func<>` with two inputs), which is shown in the method's signature (e.g. `@acc;@current: combiner`) and used for the placeholders when completing it. Lambdas without it are shown with a single `@x` variable.

A method registered in a namespace (with `[JoltExternalMethod(Namespace = "acme")]` or `MethodRegistration.WithNamespace("acme")`) gives it in an optional `namespace` property (e.g. `{ "name": "padStart", "namespace": "acme" }`). Transformers can call it by its qualified name (`#acme.padStart(...)`), or by its name alone when no standard library method, custom method outside of any namespace, or method in another namespace has that name, as Jolt resolves it. Method completions also list the root namespaces in use (e.g. `acme`). Choosing one inserts it and its dot, and the list then offers the methods directly in that namespace and the namespaces within it (e.g. `acme.orders`), so you can step down one level at a time. Typing a namespace and a dot yourself (e.g. `#acme.`) does the same. The method you choose is inserted by its qualified name (e.g. `#acme.padStart(...)`). Without a namespace typed, a method in a namespace is offered and inserted by its name alone, when that name calls it. Hover shows its namespace, and qualified names are colored as one method name.

After creating the file, it would then be accessible to a transformer within that folder or a subfolder, like this:

![Custom Methods Completion](images/custom-method-completions.gif)

It's also important to note that any updates to the `methods.json` file will only be picked up by this extension when the file is saved. Unsaved definitions will not be loaded. Additionally, transformers opened from outside the workspace will only check their own folder and that file isn't watched for changes, meaning that any changes there will need to reload the VSCode window to be applied. As a last caveat, any custom methods outside of a namespace whose name collides with a defined Jolt standard library method will be ignored (as per Jolt's execution rules) and will not be available in your transformer completions or on-hover behavior. Give such a method its `namespace` instead.

Learn more: [Custom methods](https://joltlang.com/getting-started/vscode-extension/#custom-methods) on the Jolt docs site.

### Validation

As you edit a transformer, it is validated by the Jolt library itself (the same validation as `JoltTransformer.Validate()`), and any problems are shown in the editor and the Problems panel. This includes invalid JSON, expression syntax errors, undeclared variables, methods used where they aren't allowed, the wrong number of arguments to a method, and the use of unsafe methods (as warnings). In a Jolt test file (with a `testGroups` array), the transformer in each test is validated on its own.

Each problem's code (e.g. `JLT562`) links to its page in the [error code reference](https://joltlang.com/reference/errors/), which explains what it means and how to fix it, with an example.

Without a `.jolt/methods.json` file, calls to methods that aren't in the standard library aren't reported, since they may be custom methods that the extension doesn't know about. The exception is a name that's very close to a standard library method (e.g. `#valeuOf`), which is reported as a warning since it's most likely a misspelling.

Validation also uses your `.jolt/methods.json` files in a trusted workspace. Calls to methods that aren't standard library methods or listed in an applicable `methods.json` file are reported as unknown, and when no `methods.json` file applies to a transformer, unknown methods aren't reported at all. Similarly, you can list the names of the transformers that your application registers, so that `#transformWith()` calls using any other transformer name are reported:

```json
{
  "transformers": ["address", "person"],
  "methods": []
}
```

Only open transformers are validated as you edit them. To find the problems in every transformer in the workspace (every `*.jolt.json` file not excluded by `files.exclude`), run **Jolt: Validate All Transformers**, which lists them in the Problems panel and shows a summary when it's done. After that, those problems are kept up to date: a transformer is validated again when it changes on disk or is closed, and they all are when a `methods.json` file or a validation setting changes. While a transformer is open, its problems come from the edits you're making, saved or not. To have every transformer validated without running the command, turn on the `jolt.validation.allTransformers` setting, which takes effect once the extension starts (when a transformer is opened, or a Jolt command is run).

Transformer names from all of the applicable `methods.json` files are combined, and when none of them have a `transformers` property, `#transformWith()` calls aren't checked.

Learn more: [Validation](https://joltlang.com/getting-started/vscode-extension/#validation) on the Jolt docs site.

### Transformer Navigation

**Go to Definition** (`F12`) on the transformer name in a `#transformWith()` call, such as `'address'` in `#transformWith($.address, 'address')`, opens that transformer. The name is also a link (`Ctrl+Click`), and hovering over it shows the file it goes to. By default, it goes to the transformers in the workspace named after it (`address.jolt.json`), closest to the current transformer first. If your application registers a transformer under a name that isn't its file's name, give its file in the `methods.json` file that lists it, relative to the folder that has the `.jolt` folder:

```json
{
  "transformers": [
    "person",
    { "name": "address", "path": "shared/postal-address.jolt.json" }
  ]
}
```

When no file is found, Go to Definition opens the `methods.json` entry that lists the name instead. Only names written as string literals can be followed, since others aren't known until the transformer runs. The [preview](#calling-other-transformers) finds the transformers that a transformer calls in the same way, to run them along with it.

Learn more: [Navigating transformers](https://joltlang.com/getting-started/vscode-extension/#transformers) on the Jolt docs site.

### Quick Fixes

Some validation problems come with quick fixes (`Ctrl+.`, or the light bulb):
* **Unknown methods:** change the call to a method with a similar name (e.g. `#valeuOf` to `#valueOf`), or add the method to the closest applicable `.jolt/methods.json` file (creating one in the transformer's folder if there isn't one). The new entry's parameters are inferred from the call, including lambdas and the variables they bind, and the file opens on it so that you can fill in its description.
* **Undeclared variables:** change the reference to a variable in scope with a similar name, or declare the variable just before the property that uses it.
* **A name in several namespaces** (`JLT606`): change the call to the qualified name of one of the methods (e.g. `#shout` to `#acme.shout`).

On a call to a custom method in a namespace, the light bulb also offers to add or remove its namespace, for that call or for every call by the same name in the file:
* **Qualify with its namespace:** `#shout(...)` becomes `#acme.shout(...)`.
* **Remove the namespace:** `#acme.shout(...)` becomes `#shout(...)`, when the name alone calls the same method.
* **Call the method in a namespace instead:** when a name alone calls a standard library method or a custom method outside of any namespace, but a method in a namespace has it too, the call can be changed to the qualified name (e.g. `#padStart(...)` to `#acme.padStart(...)`). This is how a transformer gets back to calling your method after a new version of Jolt adds a standard library method with its name.

Learn more: [Quick fixes](https://joltlang.com/getting-started/vscode-extension/#quick-fixes) on the Jolt docs site.

### Refactorings

The **Refactor...** command (`Ctrl+Shift+R`) and the light bulb offer these refactorings:
* **Convert to pipe:** on a method call's name, turns `#toUpperCase(#trim(@name))` into `#trim(@name)->#toUpperCase()`. A pipe passes the value before it as the first argument of the call after it, so a first argument that can't start a pipe is read with `#valueOf` (a JSON Path) or put in parentheses (e.g. `(@a + 1)->#toString()`).
* **Convert to nested call:** on a piped call's name, turns `#trim(@name)->#toUpperCase()` back into `#toUpperCase(#trim(@name))`.
* **Extract to variable:** with an expression selected in a property value, declares a variable with its value just before the property, and uses the variable in its place. The variable is named after what it holds (e.g. `@country` for `$.order.country`), and you can rename it straight away. A JSON Path is declared as `#valueOf(...)`, since a value starting with `$` isn't an expression.
* **Inline variable:** on a variable declared by a property (`"@total": ...`), replaces each reference with its value and removes the declaration. A reference that is a whole value takes the declared value as it is, even an object or array, and elsewhere the value is put in parentheses where it would bind differently.

To try them out, run **Jolt: Try Refactorings**, which opens an unsaved sample transformer with a place for each one. Expressions are read by the language server with the tokenizer of the Jolt library in use (including your own, with `jolt.library.path`), so refactorings read them exactly as Jolt does. They need validation to be turned on, and none are offered in an expression that Jolt can't read.

A refactoring that would change what the transformer does is shown in the **Refactor...** menu with the reason, but can't be applied. These are:
* a null-conditional pipe (`?->`) or step (`?.`), which skips the rest of its chain and so can't become a nested call;
* an expression that is only part of an operation (`@b - @c` in `@a - @b - @c`);
* an expression after `??`, `&&`, or `||`, which is only evaluated when needed;
* an expression that uses a variable that isn't available before its property, such as a loop item or a lambda parameter;
* a variable whose value means something else where it's used.

Learn more: [Refactorings](https://joltlang.com/getting-started/vscode-extension/#refactorings) on the Jolt docs site.

### Preview

You can see what a transformer produces without leaving the editor. Use the **Open Preview to the Side** button in a transformer's title bar (or **Jolt: Open Preview to the Side**) to run it against an input file and show its output beside it. When the current editor isn't a transformer, such as when the command is run from the walkthrough, it previews the transformer shown in another editor. If there isn't exactly one, it asks which of the workspace's transformers to preview, starting with the one you last previewed. The preview runs again as you edit the transformer or the input file, saved or not, and its first lines describe the run: the input file used, how long it took, and any error (along with the output of the last successful run).

![Transformer Preview With Mocks](images/transformer-preview-input-with-mocks.gif)

A transformer's input files are kept in a folder named after it, inside a `.jolt` folder next to it. For `orders.jolt.json`, they'd be in `.jolt/orders/`, such as `.jolt/orders/multi-item-order.input.json`. When a transformer has no input files yet, the preview offers to create one, asking for its name. Otherwise it runs against the input file you last chose for it, or the first one by name. The code lenses at the top of the preview show the current input file: click it to switch to another one (or to open it, when it's the only one), or click **New Input File** to create another. The **Choose Preview Input** and **Open Preview Input File** buttons in the preview's title bar do the same.

An input file holds the source document in its `input` property. Since your custom methods are part of your application, the preview can't call them, so `mocks` gives the value that each one returns instead. With just `returns`, a mock returns the same value whatever its arguments:

```json
{
    "input": { "order": { "country": "DE", "items": [] } },
    "mocks": {
        "lookupRegion": { "returns": "EMEA" }
    }
}
```

To return a value for particular arguments, give a mock `cases`, each with the `args` that a call must have and the value that it `returns`. The first case that matches a call gives its value, and the `returns` beside the cases is used when none of them match:

```json
"lookupRegion": {
    "cases": [
        { "args": ["DE"], "returns": "EMEA" },
        { "args": ["US"], "returns": "AMER" }
    ],
    "returns": "Unknown"
}
```

Arguments are compared as JSON, so numbers match by value (`2` matches `2.0`) and objects match in any property order, and a call must have the same number of arguments as the case. A missing value (e.g. `$.missing`) is `null`. A lambda argument matches anything, since a mock never calls it, so you can put `null` in its place. When no case matches and there's no `returns` beside the cases, the preview reports the call's arguments, ready to copy into a new case.

New input files include a mock to fill in for each custom method that the transformer calls (from your `.jolt/methods.json` files, in a trusted workspace). Calling a custom method from a `methods.json` file that has no mock is reported in the preview. A mock for a standard library method is ignored, since Jolt doesn't allow a custom method with the same name as a standard library method outside of a namespace, and the preview warns about it. A custom method in a namespace is mocked by its qualified name (e.g. `"acme.padStart"`), however the transformer calls it.

The preview runs transformers with the language server, so it needs validation to be turned on. If it's off when you open a preview, you'll be asked whether to turn it on. Transformers that take longer than 10 seconds to run are reported as timed out, and Jolt test files (with a `testGroups` array) can't be previewed.

Learn more: [Preview](https://joltlang.com/getting-started/vscode-extension/#preview) on the Jolt docs site.

#### Calling Other Transformers

When a transformer calls others with `#transformWith()`, the preview runs them too. It finds each one the way [Go to Definition](#transformer-navigation) does: the file that a `methods.json` file gives for its name, or else the transformer named after it, closest first. It then follows the calls in those transformers in turn. They run with their current text, saved or not, and the preview runs again as you edit them.

The called transformers are given the data that the transformer passes to them, so they use the previewed transformer's input file, including its `mocks`. Add a mock there for each custom method that a called transformer uses; new input files include these as well. Each name is run from a single file, since Jolt calls a transformer by its name alone. The preview tells you when a name has no file, when it could be any of several files (and which one it runs), and when a called transformer has errors.

Learn more: [Calling other transformers](https://joltlang.com/getting-started/vscode-extension/#calling-other-transformers) on the Jolt docs site.

#### Intermediate Values and Timings

While a transformer's preview is open, each of its expressions shows what it evaluated to in the latest run, and how long it took, after it in the editor (e.g. `= 42 · 0.3 ms`). An expression evaluated more than once, such as in a `#foreach` loop's template or a lambda, shows how many times (e.g. `×12 = 10, … · 3.1 ms`), and one that failed shows its error code (e.g. `⚠ JLT587`).

![Transformer Preview With Execution Flow](images/transformer-preview-input-with-mocks-and-introspection.gif)

Hover over an expression to see more: its values (the first few distinct ones, when it ran more than once), how long it took in all and of its own (leaving out its parts), the longest single run, and any error. Hovering over part of an expression, such as a method call, variable, path or operator within it, shows that part as well. The preview's header lists the expressions that took the most time of their own, with their lines.

The values and times are for the text that ran, so they go as soon as you edit the transformer, and come back when the preview runs it again. Those of transformers that `#transformWith()` calls are shown in them as well. The `jolt.preview.intermediateValues` setting chooses which are shown: `expressions` (the default) for each whole expression, `all` for each part of one as well, or `off` for none. Times are approximate, and include the time taken to record them, so they're best for comparing expressions with each other.

Learn more: [Intermediate values and timings](https://joltlang.com/getting-started/vscode-extension/#intermediate-values-and-timings) on the Jolt docs site.

#### Expected Outputs

Once the output for an input file looks right, click **Save as Expected** above the preview to keep it beside the input file, e.g. `.jolt/orders/multi-item-order.expected.json` for `multi-item-order.input.json`. From then on, the preview compares each run's output with it and says whether it **Matches Expected** or **Differs from Expected**. Click the latter to see the differences side by side, or **Update Expected** when the new output is the right one. Outputs are compared as JSON, so formatting and the order of properties don't matter, and numbers match by value. The expected file is an ordinary JSON file, so you can also write or edit it yourself, and the preview compares again as you do.

Learn more: [Expected outputs](https://joltlang.com/getting-started/vscode-extension/#expected-outputs) on the Jolt docs site.

#### Paths From Input Files

A transformer's input files also help you write its JSON Paths:
* **Completion:** after a `.` in a path, such as `$.order.`, the properties found at that path in any of the transformer's input files are offered, in the order they're in. A name that can't follow a dot, such as `first-name`, is written in brackets (`$['first-name']`).
* **Hover:** hovering over a path shows its value in each input file, starting with the one that the preview is using. Hovering over part of a path, such as `order` in `$.order.country`, shows the value up to that part.
* **Missing paths:** a path that none of the input files have a value at is pointed out as information in the Problems panel, which usually means a misspelled name, or input files that don't cover that part of the transformer. Paths that can rightly select nothing aren't checked: those with a wildcard or filter, and those in an expression with `#exists`, `#isMissing`, `??` or `?->`. Turn this off with the `jolt.preview.reportMissingPaths` setting.

Paths are looked up the way that Jolt does: a `#foreach` source is looked for in the elements of the enclosing loops first, and any other path starts from the source document. Paths with a filter, slice, union, or recursive descent (`..`) aren't worked out, and neither are paths within a loop over something other than a path, such as a variable.

Learn more: [Paths from input files](https://joltlang.com/getting-started/vscode-extension/#paths-from-input-files) on the Jolt docs site.

### Language Status

The language status area of the status bar (the `{ }` next to "Jolt") shows whether validation is running, starting, turned off, or has failed (and why), along with the `methods.json` files that apply to the current transformer, which you can open from there. It also shows the version of Jolt that this extension's completions, hover and validation are based on.

If the language server can't be started, the warning offers to show its output, retry, or turn validation off. The included Jolt version is also shown at the end of each standard library method's hover documentation (see [Known Issues](#known-issues)).

Learn more: [Language status](https://joltlang.com/getting-started/vscode-extension/#language-status) on the Jolt docs site.

### Matching Your Application's Jolt Version

This extension includes its own copy of the Jolt library, which may not be the version your application uses. It reads the `Jolt` package version from the .NET projects in your workspace (`PackageReference` and `<Version>` elements, central `PackageVersion`s in `Directory.Packages.props`, and `packages.config` files). When they use another version, it tells you once, and the Jolt version in the language status is marked with a warning, e.g. `Jolt 3.0.0 (projects use 3.1.0)`.

To validate and preview transformers with your application's version, click **Use 3.1.0** there (or run **Jolt: Use the Jolt Version of Your Projects**). That finds the package in your NuGet package cache (restore or build your project first) and sets `jolt.library.path` for the workspace. You can also set `jolt.library.path` yourself to any `Jolt.dll`, or a folder that has one. **Jolt: Use the Included Jolt Library** switches back.

The language server is built for one major version of Jolt (the included one's), so `jolt.library.path` must be the same major version, and no older than the included version. A library that can't be used is reported, and the included one is used instead. Completions and hover are always based on the included library. Since the server runs the library's code, `jolt.library.path` is only read from workspace settings in a trusted workspace. To stop checking your projects' version, turn off `jolt.library.checkProjectVersion`.

Learn more: [Matching your application's Jolt version](https://joltlang.com/getting-started/vscode-extension/#matching-your-applications-jolt-version) on the Jolt docs site.

## Commands

The following commands are available from the Command Palette:
* **Jolt: New Transformer**: creates a transformer with a sample input file and opens it with its preview (see [Getting Started](#getting-started)). Also in **File > New File...** and the Explorer's context menu for a folder.
* **Jolt: Create Methods File**: creates a `.jolt/methods.json` file in a folder, listing the custom methods and transformers that the transformers in and below it use but no methods file lists yet, or adds those missing from the folder's existing one (see [Custom Method Completions](#custom-method-completions)). Also in the Explorer's context menu for a folder.
* **Jolt: Get Started with Jolt**: opens the extension's walkthrough.
* **Jolt: Try Refactorings**: opens an unsaved sample transformer with the **Refactor...** menu open, to try out the [refactorings](#refactorings).
* **Jolt: Open Preview to the Side**: shows the output of the current transformer for an input file beside it. Also available as a button in a transformer's title bar.
* **Jolt: Choose Preview Input**: switches the preview to another of the transformer's input files. Also available as a button in the preview's title bar.
* **Jolt: Open Preview Input File**: opens the input file that the preview is using. Also available as a button in the preview's title bar.
* **Jolt: New Preview Input File**: creates a new input file for the transformer, with a mock to fill in for each custom method that it calls (in a trusted workspace).
* **Jolt: Save Preview Output as Expected**: saves the preview's output as the one expected from its input file, which later runs are compared with. Also available as a code lens above the preview.
* **Jolt: Compare Preview Output with Expected**: shows the differences between the preview's output and the expected one.
* **Jolt: Open Expected Preview Output**: opens the output expected from the preview's input file.
* **Jolt: Validate All Transformers**: validates every transformer in the workspace, including those that aren't open, and keeps their problems up to date afterwards.
* **Jolt: Use the Jolt Version of Your Projects**: validates and previews transformers with the version of the Jolt package that your projects use, from the NuGet package cache.
* **Jolt: Use the Included Jolt Library**: validates and previews transformers with the Jolt library included with this extension again.
* **Jolt: Restart Language Server**: stops and restarts validation, e.g. after installing .NET.
* **Jolt: Show Language Server Output**: shows the language server's log, which is kept across restarts.

Learn more: [Commands](https://joltlang.com/getting-started/vscode-extension/#commands) on the Jolt docs site.

## Requirements

Validation uses the Jolt language server, which needs .NET 8 or later. If a suitable .NET runtime isn't already installed, the [.NET Install Tool](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.vscode-dotnet-runtime) extension (installed along with this one) downloads one for this extension's use. Everything else works without .NET, and validation can be turned off with the `jolt.validation.enabled` setting.

Learn more: [Requirements](https://joltlang.com/getting-started/vscode-extension/#requirements) on the Jolt docs site.

## Extension Settings

This extension offers default colorization settings via the `editor.tokenColorCustomizations` setting. This supports the following themes:
* **Dark Mode** (via `Dark 2026`, `Dark Modern`, `Dark+`, or `Visual Studio Dark`)
* **Light Mode** (via `Light 2026`, `Light Modern`, `Light+`, or `Visual Studio Light`)

Older versions of VS Code name these themes `Default Dark Modern`, `Default Dark+`, `Default Light Modern`, and `Default Light+`, which are also supported.

It also contributes the following settings:
* `jolt.completion.includeUnsafeMethods`: include unsafe library methods (such as `#eval`) in completions. Defaults to false.
* `jolt.validation.enabled`: validate transformers as you edit them. Defaults to true.
* `jolt.validation.allTransformers`: validate every transformer in the workspace, including those that aren't open, as **Jolt: Validate All Transformers** does. Defaults to false.
* `jolt.validation.allowUnsafeMethods`: don't report the use of unsafe library methods, for when your application enables them. Defaults to false.
* `jolt.files.createAsJsonc`: create new transformers and preview input files as JSONC (`.jolt.jsonc` and `.input.jsonc`), so that they can have [comments](#comments). Expected outputs are saved with their input file's kind of ending (`.expected.jsonc` for an `.input.jsonc` file). Defaults to false.
* `jolt.preview.reportMissingPaths`: point out the paths that none of a transformer's input files have a value at. Defaults to true.
* `jolt.library.path`: a Jolt library (`Jolt.dll`, or a folder that has one) to validate and preview transformers with instead of the included one. It must have the same major version as the included one. Empty by default.
* `jolt.library.checkProjectVersion`: point out when your projects use another version of the Jolt package than transformers are validated with. Defaults to true.

Learn more: [Settings](https://joltlang.com/getting-started/vscode-extension/#settings) on the Jolt docs site.

### Customizing Colors

Other themes still color Jolt expressions using their general rules for keywords, functions, variables, and so on, but you can choose your own colors for any theme (or change the defaults above) in your `editor.tokenColorCustomizations` setting. For example:

```json
"editor.tokenColorCustomizations": {
    "[One Dark Pro]": {
        "textMateRules": [
            { "scope": "support.function.builtin.jolt", "settings": { "foreground": "#61AFEF" } },
            { "scope": "variable.other.jolt", "settings": { "foreground": "#E06C75" } }
        ]
    }
}
```

The main scopes used by Jolt expressions are:

| Scope | Colors |
| --- | --- |
| `keyword.control.jolt` | Control statements, such as `#foreach`, `#match`, and `#using` |
| `support.function.builtin.jolt` | Standard library methods |
| `support.function.unsafe.jolt` | Unsafe standard library methods (underlined by default) |
| `entity.name.function.jolt` | Custom methods |
| `variable.other.jolt`, `variable.other.declaration.jolt` | Variable references and declarations |
| `variable.parameter.jolt` | Lambda parameters, `#foreach` loop items and indexes, `#using` and `#match` aliases, and `#is` pattern captures |
| `variable.language.root.jolt` | The `$` root of a path |
| `support.type.property-name.jolt` | Property names within a path |
| `string.quoted.single.jolt` | String literals |
| `constant.numeric.jolt` | Number literals |
| `constant.language.jolt` | Literals such as `true`, `false`, and `null` |
| `keyword.operator.pipe.jolt` | The pipe operators `->` and `?->` |

To see the scope of any part of a transformer, place the cursor on it and run **Developer: Inspect Editor Tokens and Scopes** from the Command Palette.

Methods and variables are also given semantic tokens, which you can color with the `editor.semanticTokenColorCustomizations` setting instead. When a theme has no color for a semantic token, the token is colored using the scope in the table below, so the scopes above still apply:

| Semantic token | Colors | Scope |
| --- | --- | --- |
| `keyword` | Control statements | `keyword.control.jolt` |
| `function.defaultLibrary` | Standard library methods | `support.function.builtin.jolt` |
| `function.defaultLibrary.unsafe` | Unsafe standard library methods | `support.function.unsafe.jolt` |
| `function` | Custom methods | `entity.name.function.jolt` |
| `variable`, `variable.declaration` | Variable references and declarations | `variable.other.jolt`, `variable.other.declaration.jolt` |
| `variable.defaultLibrary` | `@params` | `variable.language.params.jolt` |
| `parameter`, `parameter.declaration` | Lambda parameters, loop items, aliases, and pattern captures | `variable.parameter.jolt` |

For example, this colors custom methods orange in every theme:

```json
"editor.semanticTokenColorCustomizations": {
    "rules": { "function:jolt": "#FF8800" }
}
```

Only methods that are known to be available are given semantic tokens, so method names that aren't in the standard library or an applicable `methods.json` file (or any custom method, in an untrusted workspace) keep their `entity.name.function.jolt` coloring, as do references to undeclared variables. To use only the scopes above, set `"[jolt]": { "editor.semanticHighlighting.enabled": false }`.

> NOTE: Your rules are combined with this extension's defaults, but a `textMateRules` list that isn't inside a theme's brackets replaces this extension's own (which underlines unsafe methods). If you add one, include the `support.function.unsafe.jolt` rule from above in it to keep that underline.

Learn more: [Customizing colors](https://joltlang.com/getting-started/vscode-extension/#customizing-colors) on the Jolt docs site.

## Known Issues

* This extension includes its own copy of the Jolt library, so if your application uses a different version of the Jolt NuGet package, its standard library methods may not match what's offered here. You're told when your projects use another version, and validation and the preview can use your projects' version if it has the same major version (see [Matching Your Application's Jolt Version](#matching-your-applications-jolt-version)). Completions and hover are always based on the included version, which is shown in the [language status](#language-status) and at the end of each standard library method's hover documentation.
* Your projects' Jolt version is only read when it's written as a single version. A version given by an MSBuild property (e.g. `$(JoltVersion)`), a range, or a wildcard isn't compared.
* The preview can't call your custom methods, so it uses the values from the input file's `mocks` instead. A mock can return a value for particular arguments, but it can't compute one from them, and it never calls the lambdas that it's given.
* The preview only runs the transformers that `#transformWith()` calls name with a string literal, and runs at most 50 of them. Calls to any other name fail in the preview.
* Transformers that take longer than 10 seconds to run in the preview are reported as timed out.
* Jolt test files (with a `testGroups` array) can't be previewed.
* Changes to a `methods.json` file are only picked up when it's saved, and a `methods.json` file next to a transformer opened from outside the workspace isn't watched for changes.

## Release Notes

See the [CHANGELOG](CHANGELOG.md) for the changes in each version.

---

## For more information

* Please visit the [Jolt Docs site](https://joltlang.com) for complete documentation on the Jolt language.