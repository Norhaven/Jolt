Welcome to the Jolt language extension! It helps you write, check, and try out your Jolt transformers (files using the `*.jolt.json` extension, or `*.jolt.jsonc` to [write comments](#comments) in them) without leaving the editor:

* **[Syntax coloring](#syntax-coloring)** for the Jolt expressions embedded in your JSON.
* **[Completions and snippets](#completions-and-snippets)**, **[hover documentation](#hover-documentation)**, and **[signature help](#signature-help)** for library methods, your [custom methods](#custom-methods), and the variables in scope.
* **[Validation](#validation)** by the Jolt library itself as you type, with **[quick fixes](#quick-fixes)** for misspelled methods and variables, and **[refactorings](#refactorings)** for pipes and variables.
* **[Live preview](#preview)** of a transformer's output for your sample input files, with mocks for your custom methods.
* **[Go to Definition, Rename, and Find All References](#variable-navigation)** for variables and [transformers](#transformer-navigation), plus **[formatting and the Outline view](#formatting--outline)**.

New to Jolt? Run **Jolt: New Transformer** to start with a sample transformer and its preview, or **Jolt: Get Started with Jolt** for a walkthrough of the extension (see [Getting Started](#getting-started)).

The Jolt language interpreter is written in C# and published to [NuGet](https://www.nuget.org/packages/Jolt). The full documentation for both the language and this extension is on the [Jolt docs site](https://joltlang.com/), which also has a [playground](https://joltlang.com/playground/) for trying Jolt in your browser.

## Disambiguation

This is _not_ part of the much older and unrelated Java-based JSON transformation library, by coincidence also called Jolt.

## Getting Started

**Jolt: New Transformer** asks for a name and creates a transformer along with a sample input file, then opens it with its [preview](#preview). It's also in **File > New File...** and the Explorer's context menu for a folder. The **Get Started with Jolt** walkthrough (also in **Help > Welcome**) takes you through the extension's main features step by step.

Learn more: [Getting started](https://joltlang.com/getting-started/vscode-extension/#getting-started) on the Jolt docs site.

## Features

### Syntax Coloring

Jolt expressions live inside JSON strings, so the extension colors them for you, telling methods, variables, paths, operators, and literals apart. With semantic highlighting, your custom methods are also told apart from standard library methods, and loop items, aliases, pattern captures, and lambda parameters from declared variables.

![Match Expression](images/match-with-test-colorization.png)

![Foreach Loop Expression](images/foreach-test-colorization.png)

Learn more: [Syntax coloring](https://joltlang.com/getting-started/vscode-extension/#syntax-coloring) on the Jolt docs site.

### Completions and Snippets

Type `#` or `->` to see the methods available at that point in your transformer, with their signatures, and `@` for the variables in scope. Some completions insert a whole template, such as a `#foreach` loop, a `#using` block, a `#match` with its cases, or a variable declaration.

![Method And Variable Completions/Snippets](images/method-and-variable-completions.gif)

Learn more: [Completions and snippets](https://joltlang.com/getting-started/vscode-extension/#completions-and-snippets) on the Jolt docs site.

### Hover Documentation

Hover over a method to see its documentation, or over a variable to see what kind of variable it is and where it's declared.

Learn more: [Hover documentation](https://joltlang.com/getting-started/vscode-extension/#hover-documentation) on the Jolt docs site.

### Signature Help

While you write a method's arguments, its signature is shown with the current parameter highlighted, for piped and custom methods too.

Learn more: [Signature help](https://joltlang.com/getting-started/vscode-extension/#signature-help) on the Jolt docs site.

### Variable Navigation

**Go to Definition** (`F12`), **Rename** (`F2`), and **Find All References** (`Shift+F12`) work on variables and methods, following Jolt's scoping rules so that a variable that only shares a name with another is left alone.

Learn more: [Navigating variables](https://joltlang.com/getting-started/vscode-extension/#variables) on the Jolt docs site.

### Transformer Navigation

**Go to Definition** on the transformer name in a `#transformWith()` call, such as `'address'`, opens that transformer's file.

Learn more: [Navigating transformers](https://joltlang.com/getting-started/vscode-extension/#transformers) on the Jolt docs site.

### Comments

Transformers in `.jolt.jsonc` files may have `//` and `/* */` comments, which the Jolt library skips when it reads them.

```jsonc
{
    // The customer's name, as the receiving system expects it.
    "name": "#valueOf($.customer.name)->#toUpperCase()" /* e.g. "ADA" */
}
```

Learn more: [Comments](https://joltlang.com/getting-started/vscode-extension/#comments) on the Jolt docs site.

### Formatting & Outline

**Format Document** and **Format Selection** lay out the JSON while leaving your Jolt expressions untouched, and the Outline view and breadcrumbs show your transformer's structure.

Learn more: [Formatting and the Outline view](https://joltlang.com/getting-started/vscode-extension/#formatting-and-the-outline-view) on the Jolt docs site.

### Custom Methods

Describe your application's custom methods in a `.jolt/methods.json` file to get completions, hover documentation, signature help, and validation for them as well. **Jolt: Create Methods File** writes one for you from the methods your transformers use. Custom methods are only read in a trusted workspace.

![Custom Methods File](images/custom-method-file.png)

![Custom Methods Completion](images/custom-method-completions.gif)

Learn more: [Custom methods](https://joltlang.com/getting-started/vscode-extension/#custom-methods) on the Jolt docs site.

### Validation

As you edit, your transformer is validated by the Jolt library itself (the same checks as `JoltTransformer.Validate()`), and problems are shown in the editor and the Problems panel. Each problem's code links to its page in the [error code reference](https://joltlang.com/reference/errors/). **Jolt: Validate All Transformers** checks every transformer in the workspace.

Learn more: [Validation](https://joltlang.com/getting-started/vscode-extension/#validation) on the Jolt docs site.

### Quick Fixes

Some problems come with quick fixes (`Ctrl+.`), such as correcting a misspelled method or variable, adding an unknown method to your `methods.json` file, declaring a missing variable, or calling a method by its namespace.

Learn more: [Quick fixes](https://joltlang.com/getting-started/vscode-extension/#quick-fixes) on the Jolt docs site.

### Refactorings

**Refactor...** (`Ctrl+Shift+R`) can convert between nested calls and pipes, extract an expression to a variable, and inline a variable, and it won't apply one that would change what the transformer does. Run **Jolt: Try Refactorings** to try them on a sample.

Learn more: [Refactorings](https://joltlang.com/getting-started/vscode-extension/#refactorings) on the Jolt docs site.

### Preview

**Open Preview to the Side** runs a transformer against a sample input file and shows its output beside it, running again as you edit either one. Input files are kept in a `.jolt` folder next to the transformer, and since the preview can't call your application's custom methods, an input file gives `mocks` for the values they return.

![Transformer Preview With Mocks](images/transformer-preview-input-with-mocks.gif)

Learn more: [Preview](https://joltlang.com/getting-started/vscode-extension/#preview) on the Jolt docs site.

#### Calling Other Transformers

When a transformer calls others with `#transformWith()`, the preview finds and runs them too.

Learn more: [Calling other transformers](https://joltlang.com/getting-started/vscode-extension/#calling-other-transformers) on the Jolt docs site.

#### Intermediate Values and Timings

While the preview is open, each expression shows what it evaluated to and how long it took, right after it in the editor. Hover over an expression for more detail.

![Transformer Preview With Execution Flow](images/transformer-preview-input-with-mocks-and-introspection.gif)

Learn more: [Intermediate values and timings](https://joltlang.com/getting-started/vscode-extension/#intermediate-values-and-timings) on the Jolt docs site.

#### Expected Outputs

Once an input file's output looks right, **Save as Expected** keeps it, and the preview then tells you whether later runs still match it.

Learn more: [Expected outputs](https://joltlang.com/getting-started/vscode-extension/#expected-outputs) on the Jolt docs site.

#### Paths From Input Files

Your input files also help you write JSON Paths: their properties are offered as completions, hovering over a path shows its value, and paths with no value in any input file are pointed out.

Learn more: [Paths from input files](https://joltlang.com/getting-started/vscode-extension/#paths-from-input-files) on the Jolt docs site.

### Language Status

The `{ }` next to "Jolt" in the status bar shows whether validation is running, the `methods.json` files that apply to the current transformer, and the Jolt version in use.

Learn more: [Language status](https://joltlang.com/getting-started/vscode-extension/#language-status) on the Jolt docs site.

### Matching Your Application's Jolt Version

The extension includes its own copy of the Jolt library. When your .NET projects use another version, it tells you, and **Jolt: Use the Jolt Version of Your Projects** switches validation and the preview to that version.

Learn more: [Matching your application's Jolt version](https://joltlang.com/getting-started/vscode-extension/#matching-your-applications-jolt-version) on the Jolt docs site.

## Commands

All of the extension's commands are in the Command Palette under **Jolt:**, for creating transformers and methods files, working with the preview and its input files, validating every transformer, and choosing which Jolt library to use.

Learn more: [Commands](https://joltlang.com/getting-started/vscode-extension/#commands) on the Jolt docs site.

## Requirements

Validation and the preview use the Jolt language server, which needs .NET 8 or later. If it isn't installed, the [.NET Install Tool](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.vscode-dotnet-runtime) extension (installed along with this one) downloads it for this extension's use. Everything else works without .NET.

Learn more: [Requirements](https://joltlang.com/getting-started/vscode-extension/#requirements) on the Jolt docs site.

## Extension Settings

The extension's settings, all starting with `jolt.`, control completions, validation, the preview, new file types, and which Jolt library to use.

Learn more: [Settings](https://joltlang.com/getting-started/vscode-extension/#settings) on the Jolt docs site.

### Customizing Colors

Default colors are included for the built-in Dark and Light themes. Other themes color Jolt expressions with their general rules, and you can choose your own colors for any theme with `editor.tokenColorCustomizations` or `editor.semanticTokenColorCustomizations`.

Learn more: [Customizing colors](https://joltlang.com/getting-started/vscode-extension/#customizing-colors) on the Jolt docs site.

## Known Issues

The most notable is that completions and hover always describe the Jolt version included with the extension, which may differ from your application's. The preview also can't call your custom methods, so it relies on mocks.

Learn more: [Known issues](https://joltlang.com/getting-started/vscode-extension/#known-issues) on the Jolt docs site.

## Release Notes

See the [CHANGELOG](CHANGELOG.md) for the changes in each version.
