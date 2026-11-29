---
title: Writing documentation
description: How this site is built, where each kind of content lives, and how method pages are generated.
sidebar:
  order: 2
---

This site is built with [Astro Starlight](https://starlight.astro.build) from the `docs/` folder of the Jolt repository, and deployed to GitHub Pages on every push to `main` that touches `docs/`.

## Running it locally

```sh
cd docs
npm install
npm run dev      # http://localhost:4321/Jolt/
npm run build    # static output in docs/dist
```

## Where content lives

| Content | Location |
| ------- | -------- |
| Guide and host pages | `src/content/docs/**/*.md` — edit directly |
| Library method metadata and examples | `data/methods.yaml` |
| Longer prose for one method | `data/method-details/<methodName>.md` |
| Error code explanations and examples | `data/error-codes.yaml` |
| Jolt syntax highlighting | `src/grammars/*.tmLanguage.json` |
| Sidebar structure | `astro.config.mjs` |

Pages in `src/content/docs/reference/library/` and `src/content/docs/reference/errors/` are **generated**. Don't edit them; they're overwritten on every build and aren't committed.

## Adding or changing a library method

Each entry in `data/methods.yaml` becomes one page, a row in the [all methods](../../reference/library/) table, and an entry in the sidebar under its category.

```yaml
- name: toUpperCase
  category: strings
  summary: Returns the uppercase version of a string value.
  signature: "#toUpperCase(value)"
  parameters:
    - name: value
      type: path | string
      description: The string to convert.
  returns:
    type: string
    description: The uppercase string.
  validIn: [property-value]
  examples:
    - title: Uppercase a name
      source: { "name": "ada" }
      transformer: { "result": "#toUpperCase($.name)" }
      output: { "result": "ADA" }
  related: [toLowerCase]
```

| Field | Required | Notes |
| ----- | -------- | ----- |
| `name` | yes | Exactly as called, without `#`. |
| `category` | yes | One of the keys under `categories:` at the top of the file. |
| `summary` | yes | One sentence. Used in tables, search, and page descriptions. |
| `signature` | yes | Use `?` for optional parameters and `@x: body` for lambdas. |
| `parameters` | no | `optional: true` marks optional parameters. |
| `returns` | no | |
| `validIn` | yes | Any of `property-value`, `property-name`, `statement`, `match-case`. |
| `unsafe` | no | `true` for methods that need `WithUnsafeAllowed`. |
| `examples` | no | Either `expression` alone, or `source` + `transformer` + `output`. |
| `notes` | no | Markdown list items shown under **Notes**. |
| `related` | no | Other method names. |

## Examples are tests

Every example with `source`, `transformer`, and `output` is exported to `src/generated/doc-examples.json` when the site builds. `DocExampleTests` in `Tests/Jolt.Testing.Harness` runs each one against the real engine, with both the System.Text.Json and Newtonsoft libraries, so a documented example that drifts from actual behavior fails the build. Run `npm run generate` in `docs/` before `dotnet test` so the tests have the latest examples.

## Methods are checked against the engine

`npm run generate` also compares `methods.yaml` with the library methods the engine registers, read from `IDE/Extensions/VSCode/jolt/src/data/library-methods.json` (regenerate it with `dotnet run --project IDE/Tools/Jolt.LanguageMetadata`). It fails when a library method isn't documented, a documented method doesn't exist, or `unsafe` doesn't match. A `validIn` that differs from where the engine accepts the method is reported as a warning.

## Error codes

Each entry in `data/error-codes.yaml` becomes a page of the [error code reference](../../reference/errors/), at `reference/errors/<code>/` (e.g. `reference/errors/jlt562/`). The VS Code extension links each problem's code to its page, so keep those URLs stable.

```yaml
- code: JLT562
  name: AttemptedToUseUndeclaredVariable
  summary: A variable was used that isn't declared, or isn't in scope where it's used.
  details: |
    A variable is declared by naming it in a property name...
  fix: Declare the variable before using it, or correct its name.
  example:
    source: { "price": 10, "quantity": 3 }
    transformer: { "@price": "#valueOf($.price)", "total": "@price * @quantity" }
    fixed: { "@price": "#valueOf($.price)", "@quantity": "#valueOf($.quantity)", "total": "@price * @quantity" }
  see: [guide/variables, "#select"]
```

| Field | Required | Notes |
| ----- | -------- | ----- |
| `code` | yes | The code's number, as in its `[Description]` in `Jolt/Exceptions/ExceptionCode.cs`. |
| `name` | yes | Its `ExceptionCode` member name. |
| `summary` | yes | One sentence saying what went wrong. Used in the overview table and the page description. |
| `details` | no | Markdown about when it happens. |
| `fix` | yes | Markdown saying how to fix it. |
| `message` | no | The message as shown on the page, for a template whose placeholders read badly. |
| `example` | no | Either `source` + `transformer` (+ `fixed`), or `expression` (+ `fixedExpression`) to only show it. |
| `see` | no | Library methods (`"#select"`, quoted because of the `#`) or page paths (`guide/variables`). |
| `unused` | no | `true` for a code that Jolt defines but doesn't raise. |
| `internal` | no | `true` for a code that points to a problem inside Jolt rather than in a transformer. |

The rest of each page comes from the Jolt source: the message template from `Jolt/Exceptions/Error.cs`, and the group and exception type from where the code is defined. `npm run generate` fails when a code isn't documented, a documented code or name doesn't match the source, or `unused` doesn't match whether Jolt raises the code.

Examples with `source` and `transformer` are exported to `src/generated/error-examples.json`. `ErrorExampleTests` in `Tests/Jolt.Testing.Harness` checks that each one raises its code, from `Validate()` or from `Transform()`, and that its `fixed` transformer validates and transforms without any issues. Since Jolt often reports an earlier problem first, check that an example raises the code you meant, rather than another one, by running the tests.

## The playground

The [playground](../../playground/) runs the real engine in the browser. It has three parts:

| Part | Location |
| ---- | -------- |
| The engine, compiled to WebAssembly | `playground/` (a .NET project that references `Jolt` and `Jolt.Json.DotNet` from source) |
| A Web Worker that hosts the engine | `playground/engine-worker.js` |
| The page and editors (CodeMirror) | `src/components/playground/` and `src/content/docs/playground.mdx` |

Build the engine once before `npm run dev` (it needs the .NET 10 SDK):

```sh
npm run engine
```

This publishes `playground/` and copies the runtime and the worker into `public/playground/engine/<version>/`, which isn't committed. Without it, the playground page loads but reports that the engine hasn't been built.

`<version>` is a hash of the engine files, so each deploy serves its engine at new URLs. GitHub Pages lets browsers reuse files for up to 10 minutes, and the runtime's file names don't change between builds, so a fixed path could leave a browser mixing files from two deploys. The page is pointed at the version folder when the site builds, and only the current version is deployed: a tab left open across a deploy is told to reload rather than loading an engine that doesn't match it. If you change `engine-worker.js`, run `npm run engine` again to copy it.

Validation in the playground compiles in the language server's `Mapping/` and `Validation/` files, so its squiggles match the VS Code extension. The external methods it registers are in `playground/PlaygroundMethods.cs`, matching the [external methods](../../host/external-methods/) page.

### Trimming

Publishing trims unused code, but Jolt finds methods through reflection. `Jolt`, `Jolt.Json.DotNet` and the playground itself are kept whole with `TrimmerRootAssembly` in `Jolt.Playground.csproj`. If something works with `dotnet run` but fails in the published playground (typically "unable to find method"), something else needs rooting there.

### Share links and "Try it"

Playground state is stored in the URL hash as `#code=` followed by deflate-compressed, base64url-encoded JSON. `src/components/playground/share.js` does the encoding, and the generator imports it to build the **Try it in the playground** link under every complete example in `methods.yaml`.

## Longer explanations

For anything beyond a summary and examples, such as a walkthrough, edge cases, or design rationale, create `data/method-details/<name>.md`. Its contents are appended to the generated page under **Details**. See `data/method-details/summarizeWith.md` for an example.
