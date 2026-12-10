---
title: VS Code extension
description: Syntax coloring, completions, live validation, refactorings and a live preview for Jolt transformers in VS Code.
sidebar:
  order: 4
---

The [Jolt Language extension for VS Code](https://marketplace.visualstudio.com/items?itemName=Norhaven.jolt) helps you write, check and try out transformers without leaving the editor. It works with `*.jolt.json` files, and with `*.jolt.jsonc` files when you want to [write comments](#comments). It provides:

- **[Syntax coloring](#syntax-coloring)** for the Jolt expressions inside your JSON
- **[Completions](#completions-and-snippets)**, **[hover documentation](#hover-documentation)** and **[signature help](#signature-help)** for library methods, your [custom methods](#custom-methods) and the variables in scope
- **[Validation](#validation)** by the Jolt library itself as you type, the same checks that [`Validate()`](../../host/validation/) runs, with **[quick fixes](#quick-fixes)** and **[refactorings](#refactorings)**
- **A [live preview](#preview)** of a transformer's output for your sample input files, with mocks for your custom methods, and each expression's value and timing shown beside it in the editor
- **[Go to Definition, Rename and Find All References](#navigation)** for variables and transformers, plus [formatting and the Outline view](#formatting-and-the-outline-view)

Install it from the [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=Norhaven.jolt) or the [OpenVSX Registry](https://open-vsx.org/extension/Norhaven/jolt), or search for **Jolt** in the Extensions view.

## Getting started

Run **Jolt: New Transformer** from the Command Palette. It's also in **File > New File...** and in the Explorer's context menu for a folder. It asks for a name and creates the transformer in the folder you've selected in the Explorer, or else the current file's folder or a workspace folder. For a transformer named `orders`, it creates:

- `orders.jolt.json`, a sample transformer that uses paths, methods, a pipe, a variable and a `#foreach` loop, for you to change into what you need
- `.jolt/orders/example.input.json`, a sample input file for the [preview](#preview)

It then opens the transformer with its preview beside it.

The **Get Started with Jolt** walkthrough (run **Jolt: Get Started with Jolt**, or open **Help > Welcome**) covers creating and previewing a transformer, describing your application's custom methods, validating all of your transformers, writing and refactoring expressions, and matching your application's Jolt version. Each step's **Learn more** link opens its page beside the walkthrough. VS Code otherwise shows that page only when the walkthrough is wide enough for two columns.

## Requirements

[Validation](#validation) and the [preview](#preview) use the Jolt language server, which needs .NET 8 or later. If a suitable .NET runtime isn't installed, the [.NET Install Tool](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.vscode-dotnet-runtime) extension, which is installed along with this one, downloads one for the extension to use. Everything else works without .NET. To turn validation off, use the `jolt.validation.enabled` setting.

## Writing transformers

### Syntax coloring

Jolt expressions live inside JSON strings, and with plain JSON coloring they're hard to read. The extension colors methods, variables, paths, literals and operators within them.

Coloring also depends on what each name refers to (semantic highlighting). Custom methods from your [`methods.json` files](#custom-methods) are colored differently from standard library methods. Loop items, aliases, pattern captures and lambda parameters are colored differently from variables declared with `"@name"` or `into @name`. Coloring updates when you save a `methods.json` file, and it works in any theme that supports semantic highlighting. To choose your own colors, see [Customizing colors](#customizing-colors).

![A #match expression colored by the extension](../../../assets/vscode/match-with-test-colorization.png)

![A #foreach loop colored by the extension](../../../assets/vscode/foreach-test-colorization.png)

### Completions and snippets

When you type `#` to start a method or `->` to pipe into one, you get a list of the methods that are valid at that point in the transformer, with their signatures. Choosing one inserts a snippet with placeholders for its arguments. Variable completions work the same way and offer only the variables in scope at the cursor. Unsafe methods such as [`#eval`](../../reference/library/eval/) are left out unless you turn on `jolt.completion.includeUnsafeMethods`.

Some completions insert a whole property. Examples are a `#foreach` loop with its template, a `#using` block with its statements, a `#match` with its cases, and a variable declaration. To see them, start a new property name with `"#` or `"@`, or type those characters without the quote. Choosing one replaces the property name you've started with the whole property, value included. Any commas needed to separate it from its neighbors are added for you.

![Method and variable completions and snippets](../../../assets/vscode/method-and-variable-completions.gif)

### Hover documentation

Hover over a method to see its documentation, so you don't need to look it up on this site. The documentation for a standard library method ends with the version of Jolt it comes from (see [Matching your application's Jolt version](#matching-your-applications-jolt-version)).

Hovering over a variable shows what kind of variable it is (for example a `#foreach` loop item, a lambda parameter or a `#match` pattern capture). It also shows the property name or expression that declares the variable.

### Signature help

While you write a method's arguments, its signature is shown with the current parameter highlighted. The signature includes any optional parameters that the completion snippet left out. This also works for piped methods, where the pipe supplies the first parameter, and for your custom methods. To bring it back up within a method's arguments, press `Ctrl+Space`, which also shows completions, or `Ctrl+Shift+Space` for the signature alone.

### Comments

A transformer in a `.jolt.jsonc` file may have comments (`// ...` and `/* ... */`, as JSONC allows), to explain what its parts do. Comments aren't part of the Jolt language, and the Jolt library skips them when it reads a transformer. **Toggle Line Comment** (`Ctrl+/`) and **Toggle Block Comment** (`Shift+Alt+A`) add and remove them, and everything else works as it does in a `.jolt.json` file. A `.jolt.json` file is kept to strict JSON, so comments in one are reported as errors.

```jolt title="customer.jolt.jsonc"
{
    // The customer's name, as the receiving system expects it.
    "name": "#valueOf($.customer.name)->#toUpperCase()" /* e.g. "ADA" */
}
```

Both kinds of file are found by name in the same way. For example, `#transformWith($.address, 'address')` goes to `address.jolt.json` or `address.jolt.jsonc`, and the preview inputs for either are kept in `.jolt/address/`. So a folder shouldn't have both.

Preview input files may be JSONC too (`.input.jsonc`), and the output expected from one is saved as `.expected.jsonc`. To have **Jolt: New Transformer** and **New Input** create JSONC files, turn on `jolt.files.createAsJsonc`.

### Formatting and the Outline view

**Format Document** and **Format Selection** lay out a transformer's JSON and leave your Jolt expressions untouched. The Outline view and breadcrumbs show the transformer's structure, and mark properties that call a method (such as `#foreach(...)`) or declare a variable (such as `@total`).

## Navigation

### Variables

On a variable, **Go to Definition** (`F12`) jumps to its declaration. On a custom method, it opens the `methods.json` file that defines it.

**Rename** (`F2`) a variable, or **Find All References** (`Shift+F12`) to it, to cover its declaration and every reference to it. Other variables with the same name, such as a lambda parameter that shadows an outer variable, are left alone. Placing the cursor on a variable highlights its other occurrences in the same way.

### Transformers

On the transformer name in a [`#transformWith`](../../reference/library/transformwith/) call, such as `'address'` in `#transformWith($.address, 'address')`, **Go to Definition** (`F12`) opens that transformer. The name is also a link (`Ctrl+Click`), and hovering over it shows the file it goes to.

By default, the name goes to the transformers in the workspace with that name (`address.jolt.json`), closest to the current transformer first. Your application may [register a transformer](../../host/transformer-composition/) under a name that isn't its file name. In that case, give its file in the `methods.json` file that lists it. The path is relative to the folder that contains the `.jolt` folder:

```json title=".jolt/methods.json"
{
  "transformers": [
    "person",
    { "name": "address", "path": "shared/postal-address.jolt.json" }
  ]
}
```

When no file is found, Go to Definition opens the `methods.json` entry that lists the name instead. Only names written as string literals can be followed, since other names aren't known until the transformer runs. The preview finds the [transformers a transformer calls](#calling-other-transformers) in the same way.

## Custom methods

The extension can provide completions, hover documentation, signature help and validation for your application's [external methods](../../host/external-methods/) too. You describe them in `methods.json` files.

To find them, the extension looks for a `.jolt` folder containing a `methods.json` file. It starts in the transformer's folder and walks up until it reaches the workspace root or a `methods.json` file with `"root": true`. All the files found this way are merged. A file closer to the transformer overrides methods with the same name from files higher up. So you can organize your folders to match the [instance methods](../../host/external-methods/#instance-methods) each set of transformers has available.

:::caution[Workspace trust]
Custom methods aren't read in an untrusted workspace, for security. The rest of the extension still works there. Make sure your `methods.json` files are benign before you trust a workspace.
:::

You don't have to write the file from scratch. **Jolt: Create Methods File**, also in the Explorer's context menu for a folder, creates a `.jolt/methods.json` file in a folder. It lists the custom methods and transformers that the transformers in and below that folder use and that no methods file lists yet. If the folder already has a file, the command adds the missing ones to it. Here's an example of a `methods.json` file:

```json title=".jolt/methods.json"
{
    "root": true,
    "methods": [
        {
            "name": "exampleCustomMethod",
            "description": "This is an example of a custom method that takes a string and a lambda",
            "example": "#exampleCustomMethod('some string', @x: @x.someProperty)",
            "parameters": [
                { "name": "inputString", "kind": "value" },
                { "name": "inputFilter", "kind": "lambda" }
            ]
        }
    ]
}
```

Transformers in that folder or its subfolders can then use the method:

![Completions for a custom method](../../../assets/vscode/custom-method-completions.gif)

Each method may also have these optional properties:

- **`returnType`**: the method's C# return type (for example `"returnType": "OrderSummary"`), shown with its documentation in completions and on hover.
- **`lambdaVariables`**, on a parameter whose `kind` is `lambda`: the one or two variables the lambda binds. For example, use `"lambdaVariables": ["acc", "current"]` for a `Func<>` with [two inputs](../../host/external-methods/#two-parameters-with-a-custom-type). They're shown in the method's signature (`@acc;@current: combiner`) and used as placeholders when completing it. Lambdas without it are shown with a single `@x` variable.
- **`namespace`**: the [namespace](../../host/external-methods/#namespaces) a method is registered in, with `[JoltExternalMethod(Namespace = "acme")]` or `MethodRegistration.WithNamespace("acme")`. For example: `{ "name": "padStart", "namespace": "acme" }`.

A transformer can call a method in a namespace by its qualified name (`#acme.padStart(...)`). It can also use the name alone when no other method has that name, whether a standard library method, a custom method outside any namespace or a method in another namespace. This follows the way Jolt resolves the call. Method completions list the root namespaces in use, such as `acme`. Choosing one inserts it and its dot. The list then offers the methods directly in that namespace and the namespaces within it (such as `acme.orders`), so you can go down one level at a time. Typing a namespace and a dot yourself (`#acme.`) does the same. The method you choose is inserted by its qualified name. When you haven't typed a namespace, a method in a namespace is offered and inserted by its name alone, if that name calls it. Hover shows the method's namespace, and a qualified name is colored as one method name.

A `methods.json` file can also list the names of the transformers your application registers. Then [validation](#validation) can check `#transformWith` calls, and [navigation](#transformers) and the preview can find the right files.

Keep these in mind:

- Changes to a `methods.json` file are picked up only when you save it.
- A transformer opened from outside the workspace checks only its own folder, and that `methods.json` file isn't watched for changes. Reload the VS Code window to apply changes to it.
- A custom method outside any namespace with the same name as a standard library method is ignored, as it is when Jolt runs. It isn't offered in completions or hover. Give it a `namespace` instead.

## Validation

As you edit a transformer, the Jolt library itself validates it, with the same checks as [`JoltTransformer.Validate()`](../../host/validation/). Problems are shown in the editor and in the Problems panel. They include:

- invalid JSON and expression syntax errors
- undeclared variables
- methods used where they aren't allowed
- the wrong number of arguments to a method
- uses of [unsafe methods](../../host/options/#unsafe-methods), as warnings. Turn on `jolt.validation.allowUnsafeMethods` if your application enables unsafe methods.

Each problem's code (such as `JLT562`) links to its page in the [error code reference](../../reference/errors/), which explains what the code means and how to fix it, with an example. In a Jolt test file (one with a `testGroups` array), the transformer in each test is validated on its own.

How unknown methods are reported depends on your [`methods.json` files](#custom-methods), in a trusted workspace:

- **When no `methods.json` file applies to a transformer**, calls to methods that aren't in the standard library aren't reported, since they may be custom methods the extension doesn't know about. The exception is a name very close to a standard library method's (such as `#valeuOf`), which is reported as a warning, since it's most likely a misspelling.
- **When one or more apply**, calls to methods that aren't in the standard library or in an applicable file are reported as unknown.

Similarly, list the transformers your application registers, so that `#transformWith` calls to any other name are reported:

```json title=".jolt/methods.json"
{
  "transformers": ["address", "person"],
  "methods": []
}
```

The transformer names from all the applicable `methods.json` files are combined. When none of them has a `transformers` property, `#transformWith` calls aren't checked.

### Validating every transformer

Only open transformers are validated as you edit them. To find the problems in every transformer in the workspace (each `*.jolt.json` file not excluded by `files.exclude`), run **Jolt: Validate All Transformers**. It lists them in the Problems panel and shows a summary when it's done. After that, those problems stay up to date:

- A transformer is validated again when it changes on disk or is closed.
- All of them are validated again when a `methods.json` file or a validation setting changes.
- While a transformer is open, its problems come from the edits you're making, saved or not.

To have every transformer validated without running the command, turn on `jolt.validation.allTransformers`. It takes effect once the extension starts, which happens when a transformer is opened or a Jolt command is run.

### Quick fixes

Some problems come with quick fixes (`Ctrl+.`, or the light bulb):

- **Unknown methods:** change the call to a method with a similar name (`#valeuOf` to `#valueOf`). Or add the method to the closest applicable `.jolt/methods.json` file, which is created in the transformer's folder if there isn't one. The new entry's parameters are inferred from the call, including lambdas and the variables they bind. The file then opens at the new entry so you can fill in its description.
- **Undeclared variables:** change the reference to a variable in scope with a similar name, or declare the variable just before the property that uses it.
- **A name in several namespaces** ([`JLT606`](../../reference/errors/jlt606/)): change the call to the qualified name of one of the methods (`#shout` to `#acme.shout`).

On a call to a custom method in a namespace, the light bulb can also add or remove the namespace, for that call or for every call with the same name in the file:

- **Qualify with its namespace:** `#shout(...)` becomes `#acme.shout(...)`.
- **Remove the namespace:** `#acme.shout(...)` becomes `#shout(...)`, when the name alone calls the same method.
- **Call the method in a namespace instead:** a name alone may call a standard library method or a custom method outside any namespace while a method in a namespace has the same name. Then the call can be changed to the qualified name (`#padStart(...)` to `#acme.padStart(...)`). Use this to call your own method again after a new version of Jolt adds a standard library method with its name.

## Refactorings

The **Refactor...** command (`Ctrl+Shift+R`) and the light bulb offer these refactorings:

- **Convert to pipe:** on a method call's name, turns `#toUpperCase(#trim(@name))` into `#trim(@name)->#toUpperCase()`. A [pipe](../../guide/methods-and-piping/) passes the value before it as the first argument of the call after it. So a first argument that can't start a pipe is read with `#valueOf` (for a JSON Path) or put in parentheses (`(@a + 1)->#toString()`).
- **Convert to nested call:** on a piped call's name, turns `#trim(@name)->#toUpperCase()` back into `#toUpperCase(#trim(@name))`.
- **Extract to variable:** with an expression selected in a property value, declares a [variable](../../guide/variables/) with its value just before the property and uses the variable in the expression's place. The variable is named after what it holds (`@country` for `$.order.country`), and you can rename it straight away. A JSON Path is declared as `#valueOf(...)`, since a value starting with `$` isn't an expression.
- **Inline variable:** on a variable declared by a property (`"@total": ...`), replaces each reference with the variable's value and removes the declaration. A reference that is a whole value takes the declared value as it is, even an object or array. Elsewhere, the value is put in parentheses where it would otherwise bind differently.

To try them out, run **Jolt: Try Refactorings**. It opens an unsaved sample transformer with a place to try each one.

The language server reads expressions with the tokenizer of the Jolt library in use, including your own library if you set `jolt.library.path`. So refactorings read expressions exactly as Jolt does. They need validation to be turned on, and none are offered in an expression that Jolt can't read.

A refactoring that would change what the transformer does is shown in the **Refactor...** menu with the reason, but can't be applied. This happens for:

- a null-conditional pipe (`?->`) or step (`?.`), which skips the rest of its chain and so can't become a nested call (see [Null handling](../../guide/null-handling/))
- an expression that is only part of an operation (`@b - @c` in `@a - @b - @c`)
- an expression after `??`, `&&` or `||`, which is only evaluated when needed
- an expression that uses a variable that isn't available before its property, such as a loop item or a lambda parameter
- a variable whose value means something else where it's used

## Preview

The preview shows what a transformer produces without leaving the editor. Click **Open Preview to the Side** in a transformer's title bar, or run **Jolt: Open Preview to the Side**, to run the transformer against an input file and show its output beside it.

If the current editor isn't a transformer, such as when you run the command from the walkthrough, it previews the transformer shown in another editor. If there isn't exactly one, it asks which of the workspace's transformers to preview, starting with the one you last previewed.

The preview runs again as you edit the transformer or the input file, saved or not. Its first lines describe the run: the input file used, how long it took, and any error. When there's an error, the output of the last successful run is shown with it.

![The preview with an input file that mocks a custom method](../../../assets/vscode/transformer-preview-input-with-mocks.gif)

The preview runs transformers with the language server, so it needs validation to be turned on. If validation is off when you open a preview, you're asked whether to turn it on.

### Input files

A transformer's input files are kept in a folder with its name, inside a `.jolt` folder next to it. For `orders.jolt.json`, they're in `.jolt/orders/`, for example `.jolt/orders/multi-item-order.input.json`.

When a transformer has no input files yet, the preview offers to create one and asks for its name. Otherwise it uses the input file you last chose for that transformer, or else the first one by name. The code lenses at the top of the preview show the current input file:

- Click it to switch to another input file, or to open it when it's the only one.
- Click **New Input File** to create another.

The **Choose Preview Input** and **Open Preview Input File** buttons in the preview's title bar do the same.

### Mocking custom methods

An input file holds the source document in its `input` property. The preview can't call your [custom methods](#custom-methods), since they're part of your application. Instead, `mocks` gives the value each one returns. With just `returns`, a mock returns the same value whatever its arguments are:

```json title=".jolt/orders/example.input.json"
{
    "input": { "order": { "country": "DE", "items": [] } },
    "mocks": {
        "lookupRegion": { "returns": "EMEA" }
    }
}
```

To return a value for particular arguments, give a mock `cases`, each with the `args` a call must have and the value it `returns`. The first case that matches a call gives its value. The `returns` beside the cases is used when none of them match:

```json
"lookupRegion": {
    "cases": [
        { "args": ["DE"], "returns": "EMEA" },
        { "args": ["US"], "returns": "AMER" }
    ],
    "returns": "Unknown"
}
```

How calls are matched to cases:

- Arguments are compared as JSON, so numbers match by value (`2` matches `2.0`) and objects match in any property order.
- A call must have the same number of arguments as the case.
- A missing value (such as `$.missing`) is `null`.
- A lambda argument matches anything, since a mock never calls it, so you can put `null` in its place.
- When no case matches and there's no `returns` beside the cases, the preview reports the call's arguments, ready to copy into a new case.

New input files include a mock to fill in for each custom method the transformer calls, from your `.jolt/methods.json` files in a trusted workspace. If the transformer calls a method from a `methods.json` file that has no mock, the preview reports it.

A mock for a standard library method is ignored, and the preview warns about it, because Jolt doesn't allow a custom method outside a namespace with the same name as a standard library method. A custom method in a namespace is mocked by its qualified name (such as `"acme.padStart"`), however the transformer calls it.

### Calling other transformers

When a transformer calls others with [`#transformWith`](../../reference/library/transformwith/), the preview runs them too. It finds each one the way [Go to Definition](#transformers) does: the file a `methods.json` file gives for that name, or else the transformer with that name, closest first. It then follows the calls in those transformers in turn. They run with their current text, saved or not, and the preview runs again as you edit them.

The called transformers get the data that the previewed transformer passes to them, so they use its input file, including its `mocks`. Add a mock there for each custom method that a called transformer uses. New input files include these as well.

Each name runs from a single file, since Jolt calls a transformer by its name alone. The preview tells you when:

- a name has no file
- a name could be any of several files, and which one it runs
- a called transformer has errors

### Intermediate values and timings

While a transformer's preview is open, the editor shows each of the transformer's expressions with the value it evaluated to in the latest run and how long it took, for example `= 42 · 0.3 ms`. An expression evaluated more than once, such as one in a `#foreach` loop's template or in a lambda, shows how many times (`×12 = 10, … · 3.1 ms`). An expression that failed shows its error code (`⚠ JLT587`).

![The preview showing each expression's value and timing in the editor](../../../assets/vscode/transformer-preview-input-with-mocks-and-introspection.gif)

Hover over an expression to see:

- its values (the first few distinct ones, when it ran more than once)
- how long it took in total, and on its own, leaving out its parts
- the longest single run
- any error

Hovering over part of an expression, such as a method call, variable, path or operator within it, shows that part as well. The preview's header lists the expressions that took the most time on their own, with their lines.

The values and times are for the text that ran. So they disappear as soon as you edit the transformer and return when the preview runs it again. Transformers that `#transformWith` calls show their values too. The `jolt.preview.intermediateValues` setting chooses what's shown:

- `expressions` (the default): each whole expression
- `all`: each part of an expression as well
- `off`: nothing

Times are approximate and include the time taken to record them, so use them to compare expressions with each other. The values come from the same [evaluation observer](../../host/options/#evaluation-observers) your application can use.

### Expected outputs

Once the output for an input file looks right, click **Save as Expected** above the preview. The output is saved beside the input file, for example as `.jolt/orders/multi-item-order.expected.json` for `multi-item-order.input.json`. From then on, the preview compares each run's output with the saved one and says whether it **Matches Expected** or **Differs from Expected**.

Click **Differs from Expected** to see the differences side by side, or **Update Expected** when the new output is the right one. Outputs are compared as JSON, so formatting and property order don't matter, and numbers match by value. The expected file is an ordinary JSON file, so you can also write or edit it yourself, and the preview compares again as you do.

### Paths from input files

A transformer's input files also help you write its JSON Paths:

- **Completion:** after a `.` in a path, such as `$.order.`, the properties at that path in any of the transformer's input files are offered, in the order they appear. A name that can't follow a dot, such as `first-name`, is written in brackets (`$['first-name']`).
- **Hover:** hovering over a path shows its value in each input file, starting with the one the preview is using. Hovering over part of a path, such as `order` in `$.order.country`, shows the value up to that part.
- **Missing paths:** a path that has no value in any of the input files is shown as information in the Problems panel. This usually means a misspelled name, or input files that don't cover that part of the transformer. Turn it off with `jolt.preview.reportMissingPaths`.

Some paths can rightly select nothing, so they aren't checked for missing values: paths with a wildcard or filter, and paths in an expression with [`#exists`](../../reference/library/exists/), [`#isMissing`](../../reference/library/ismissing/), `??` or `?->`.

Paths are looked up the way Jolt does it. A `#foreach` source is looked for in the elements of the enclosing loops first, and any other path starts from the source document. Paths with a filter, slice, union or recursive descent (`..`) aren't worked out. Neither are paths within a loop over something other than a path, such as a variable.

## Matching your application's Jolt version

The extension comes with its own copy of the Jolt library, which may not be the version your application uses. It reads the `Jolt` package version from the .NET projects in your workspace, from:

- `PackageReference` and `<Version>` elements
- central `PackageVersion` entries in `Directory.Packages.props`
- `packages.config` files

When your projects use another version, the extension tells you once, and marks the Jolt version in the language status with a warning, for example `Jolt 3.0.0 (projects use 3.1.0)`.

To validate and preview transformers with your application's version, click **Use 3.1.0** there, or run **Jolt: Use the Jolt Version of Your Projects**. This finds the package in your NuGet package cache (restore or build your project first) and sets `jolt.library.path` for the workspace. You can also set `jolt.library.path` yourself to a `Jolt.dll` or a folder that contains one. **Jolt: Use the Included Jolt Library** switches back.

The language server is built for one major version of Jolt, the included library's. So the library at `jolt.library.path` must have the same major version and be no older than the included version. If the library can't be used, the extension reports it and uses the included one instead. Completions and hover are always based on the included library.

Since the language server runs the library's code, `jolt.library.path` is only read from workspace settings in a trusted workspace. To stop checking your projects' version, turn off `jolt.library.checkProjectVersion`.

### Language status

The language status item in the status bar (the `{ }` next to "Jolt") shows:

- whether validation is running, starting, turned off or has failed, and why
- the `methods.json` files that apply to the current transformer, which you can open from there
- the version of Jolt that completions, hover and validation are based on

If the language server can't start, the warning lets you show its output, retry, or turn validation off.

## Commands

These commands are available from the Command Palette:

| Command | What it does |
| ------- | ------------ |
| **Jolt: New Transformer** | Creates a transformer with a sample input file and opens it with its preview (see [Getting started](#getting-started)). Also in **File > New File...** and the Explorer's context menu for a folder. |
| **Jolt: Create Methods File** | Creates or updates a folder's `.jolt/methods.json` file with the custom methods and transformers used in and below the folder (see [Custom methods](#custom-methods)). Also in the Explorer's context menu for a folder. |
| **Jolt: Get Started with Jolt** | Opens the extension's walkthrough. |
| **Jolt: Try Refactorings** | Opens an unsaved sample transformer with the **Refactor...** menu open, to try the [refactorings](#refactorings). |
| **Jolt: Open Preview to the Side** | Shows the current transformer's output for an input file beside it. Also a button in a transformer's title bar. |
| **Jolt: Choose Preview Input** | Switches the preview to another of the transformer's input files. Also a button in the preview's title bar. |
| **Jolt: Open Preview Input File** | Opens the input file the preview is using. Also a button in the preview's title bar. |
| **Jolt: New Preview Input File** | Creates an input file for the transformer, with a mock to fill in for each custom method it calls (in a trusted workspace). |
| **Jolt: Save Preview Output as Expected** | Saves the preview's output as the [expected output](#expected-outputs) for its input file, for later runs to be compared with. Also a code lens above the preview. |
| **Jolt: Compare Preview Output with Expected** | Shows the differences between the preview's output and the expected one. |
| **Jolt: Open Expected Preview Output** | Opens the output expected from the preview's input file. |
| **Jolt: Validate All Transformers** | Validates every transformer in the workspace, including those that aren't open, and keeps their problems up to date (see [Validating every transformer](#validating-every-transformer)). |
| **Jolt: Use the Jolt Version of Your Projects** | Validates and previews transformers with the Jolt package version your projects use, from the NuGet package cache. |
| **Jolt: Use the Included Jolt Library** | Switches validation and the preview back to the Jolt library included with the extension. |
| **Jolt: Restart Language Server** | Stops and restarts validation, for example after installing .NET. |
| **Jolt: Show Language Server Output** | Shows the language server's log, which is kept across restarts. |

## Settings

| Setting | Default | What it does |
| ------- | ------- | ------------ |
| `jolt.completion.includeUnsafeMethods` | `false` | Includes unsafe library methods (such as `#eval`) in completions. |
| `jolt.validation.enabled` | `true` | Validates transformers as you edit them. The preview and refactorings need this. |
| `jolt.validation.allTransformers` | `false` | Validates every transformer in the workspace, including those that aren't open, as **Jolt: Validate All Transformers** does. |
| `jolt.validation.allowUnsafeMethods` | `false` | Stops reporting uses of unsafe library methods, for when your application enables them. |
| `jolt.files.createAsJsonc` | `false` | Creates new transformers and preview input files as JSONC (`.jolt.jsonc` and `.input.jsonc`), so they can have [comments](#comments). Expected outputs are saved with the same kind of ending as their input file (`.expected.jsonc` for an `.input.jsonc` file). |
| `jolt.preview.intermediateValues` | `expressions` | Which [intermediate values and timings](#intermediate-values-and-timings) are shown in the editor: `expressions`, `all` or `off`. |
| `jolt.preview.reportMissingPaths` | `true` | Points out paths that have no value in any of a transformer's input files. |
| `jolt.library.path` | *(empty)* | A Jolt library (`Jolt.dll`, or a folder that contains one) to validate and preview transformers with instead of the included one. It must have the same major version as the included library. |
| `jolt.library.checkProjectVersion` | `true` | Points out when your projects use a different version of the Jolt package than the one transformers are validated with. |

### Customizing colors

The extension sets default colors through the `editor.tokenColorCustomizations` setting for these themes:

- **Dark:** `Dark 2026`, `Dark Modern`, `Dark+` and `Visual Studio Dark`
- **Light:** `Light 2026`, `Light Modern`, `Light+` and `Visual Studio Light`

Older versions of VS Code call these themes `Default Dark Modern`, `Default Dark+`, `Default Light Modern` and `Default Light+`, and those names are supported too.

Other themes still color Jolt expressions with their general rules for keywords, functions, variables and so on. To choose your own colors for any theme, or change the defaults, add rules to your `editor.tokenColorCustomizations` setting:

```json title="settings.json"
"editor.tokenColorCustomizations": {
    "[One Dark Pro]": {
        "textMateRules": [
            { "scope": "support.function.builtin.jolt", "settings": { "foreground": "#61AFEF" } },
            { "scope": "variable.other.jolt", "settings": { "foreground": "#E06C75" } }
        ]
    }
}
```

The main scopes in Jolt expressions are:

| Scope | Colors |
| ----- | ------ |
| `keyword.control.jolt` | Control statements, such as `#foreach`, `#match` and `#using` |
| `support.function.builtin.jolt` | Standard library methods |
| `support.function.unsafe.jolt` | Unsafe standard library methods (underlined by default) |
| `entity.name.function.jolt` | Custom methods |
| `variable.other.jolt`, `variable.other.declaration.jolt` | Variable references and declarations |
| `variable.parameter.jolt` | Lambda parameters, `#foreach` loop items and indexes, `#using` and `#match` aliases, and `#is` [pattern captures](../../guide/pattern-matching/#binding-variables-in-patterns) |
| `variable.language.root.jolt` | The `$` root of a path |
| `support.type.property-name.jolt` | Property names within a path |
| `string.quoted.single.jolt` | String literals |
| `constant.numeric.jolt` | Number literals |
| `constant.language.jolt` | Literals such as `true`, `false` and `null` |
| `keyword.operator.pipe.jolt` | The pipe operators `->` and `?->` |

To see the scope of any part of a transformer, place the cursor on it and run **Developer: Inspect Editor Tokens and Scopes** from the Command Palette.

:::note
Your rules are combined with the extension's defaults. However, a `textMateRules` list that isn't inside a theme's brackets replaces the extension's own rules, including the one that underlines unsafe methods. If you add such a list, include the `support.function.unsafe.jolt` rule in it to keep the underline.
:::

Methods and variables also get semantic tokens. You can color these with the `editor.semanticTokenColorCustomizations` setting instead. When a theme has no color for a semantic token, the token is colored with the scope listed for it in this table, so the scopes above still apply:

| Semantic token | Colors | Scope |
| -------------- | ------ | ----- |
| `keyword` | Control statements | `keyword.control.jolt` |
| `function.defaultLibrary` | Standard library methods | `support.function.builtin.jolt` |
| `function.defaultLibrary.unsafe` | Unsafe standard library methods | `support.function.unsafe.jolt` |
| `function` | Custom methods | `entity.name.function.jolt` |
| `variable`, `variable.declaration` | Variable references and declarations | `variable.other.jolt`, `variable.other.declaration.jolt` |
| `variable.defaultLibrary` | `@params` | `variable.language.params.jolt` |
| `parameter`, `parameter.declaration` | Lambda parameters, loop items, aliases and pattern captures | `variable.parameter.jolt` |

For example, this colors custom methods orange in every theme:

```json title="settings.json"
"editor.semanticTokenColorCustomizations": {
    "rules": { "function:jolt": "#FF8800" }
}
```

Only methods known to be available get semantic tokens. These keep their `entity.name.function.jolt` coloring:

- method names that aren't in the standard library or an applicable `methods.json` file
- all custom methods, in an untrusted workspace
- references to undeclared variables

To use only the scopes above, set `"[jolt]": { "editor.semanticHighlighting.enabled": false }`.

## Known issues

- The extension includes its own copy of the Jolt library. If your application uses a different version of the Jolt NuGet package, the standard library methods offered may not match it. You're told when your projects use another version. Validation and the preview can use your projects' version if it has the same major version (see [Matching your application's Jolt version](#matching-your-applications-jolt-version)). Completions and hover are always based on the included version, which is shown in the [language status](#language-status) and at the end of each standard library method's hover documentation.
- Your projects' Jolt version is only read when it's written as a single version. A version given by an MSBuild property (such as `$(JoltVersion)`), a range or a wildcard isn't compared.
- The preview can't call your custom methods, so it uses the values from the input file's `mocks` instead. A mock can return a value for particular arguments, but it can't compute one from them, and it never calls the lambdas it's given.
- The preview only runs transformers that `#transformWith` calls with a string literal name, and it runs at most 50 of them. Calls to any other name fail in the preview.
- Transformers that take longer than 10 seconds to run in the preview are reported as timed out.
- Jolt test files (with a `testGroups` array) can't be previewed.
- Changes to a `methods.json` file are only picked up when it's saved. A `methods.json` file next to a transformer opened from outside the workspace isn't watched for changes.

## Release notes

See the extension's [CHANGELOG](https://github.com/Norhaven/Jolt/blob/main/IDE/Extensions/VSCode/jolt/CHANGELOG.md) for the changes in each version.
