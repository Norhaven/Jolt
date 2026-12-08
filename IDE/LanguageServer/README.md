# Jolt Language Server

A [Language Server Protocol](https://microsoft.github.io/language-server-protocol/) server for Jolt transformers. It validates transformers with the Jolt library (the same validation as `JoltTransformer.Validate()`) and publishes the issues as diagnostics, so any editor with a language client can use it. The VS Code extension in `IDE/Extensions/VSCode/jolt` is its first client.

## Building and running

The server targets .NET 8 and rolls forward to any later runtime.

```
dotnet publish IDE/LanguageServer/Jolt.LanguageServer -c Release -o <output folder>
dotnet <output folder>/Jolt.LanguageServer.dll
```

It communicates over standard input and output (an optional `--stdio` argument is accepted and ignored), and writes its log to standard error. The tests are run with `dotnet test IDE/LanguageServer/Jolt.LanguageServer.Tests`.

The VS Code extension publishes the server into its `server` folder with `npm run build-server`, which also runs when the extension is packaged.

## Protocol

The server uses full document sync (`textDocumentSync.change` is 1) and handles these standard messages:

| Message | Behavior |
| ------- | -------- |
| `initialize` | Accepts settings as `initializationOptions` (see below). |
| `textDocument/didOpen`, `didChange` | Validates the document and publishes `textDocument/publishDiagnostics`. Changes are validated 250ms after the last edit. |
| `textDocument/didClose` | Clears the document's diagnostics and forgets its context. |
| `workspace/didChangeConfiguration` | Applies settings, either as given or under a `jolt` property, and revalidates open documents. |
| `shutdown`, `exit` | Stop validating, then exit. |

Diagnostics use `Jolt` as their source and Jolt's documented error code (e.g. `JLT562`) as their code, with a `codeDescription` linking to the code's page in the error code reference (e.g. `https://joltlang.com/reference/errors/jlt562/`), which the docs site generates from `docs/data/error-codes.yaml`. Unsafe method usage is a warning, and everything else is an error.

### Settings

```json
{ "validation": { "allowUnsafeMethods": false } }
```

When `allowUnsafeMethods` is true, the use of unsafe methods (such as `#eval`) is not reported, for applications that enable them.

### Document context

Some issues depend on what the host application provides to a transformer, which the server can't know by itself. A client describes it with the `jolt/didChangeDocumentContext` notification, which it can send before or after opening the document, and again whenever it changes:

```json
{
  "textDocument": { "uri": "file:///transformers/order.jolt.json" },
  "methods": [ { "name": "reverseString" } ],
  "transformers": [ "address" ]
}
```

- `methods` lists the external methods that the host registers, each with its `name` and, for one in a namespace, its `namespace` (e.g. `{ "name": "padStart", "namespace": "acme" }`). Calls to any other non-library method are reported as unknown. External methods accept any arguments, since only their names are known. A method in a namespace is called by its qualified name (e.g. `#acme.padStart`), or by its name alone as Jolt resolves it, and a name alone that methods in several namespaces have is reported as `JLT606`.
- `transformers` lists the transformers that the host registers. `#transformWith()` calls with any other literal transformer name are reported.

Either list can be left out (or null), meaning that it isn't known, in which case the issues that depend on it are not reported. This is also the behavior for clients that never send the notification. An empty list means that the host provides none.

### Running a transformer

The `jolt/transform` request runs a transformer against a preview input file, as the VS Code extension's preview does, and returns its output, or why it wasn't run. With `"includeEvaluations": true`, the result also has `evaluations`: what each expression, and each part of one (a method call, variable, path, operator and so on), evaluated to and how long it took. Each gives the `uri` and `range` of the expression (a whole expression covers its JSON string without the quotes), its `kind`, how many times it was evaluated (`count`, e.g. once for each item of a loop), its `totalMilliseconds`, `selfMilliseconds` (without its parts) and `maxMilliseconds`, the first few distinct `values` as JSON, and any `errorCode` and `errorMessage`, with the errors within that error as `innerErrors` (each with a `code`, when it's a Jolt error, and a `message`), outermost first. Those of the transformers that `#transformWith()` calls are placed in their own documents. At most 5,000 are given, with `evaluationsTruncated` set when there were more.

## Documents

A document is usually a single transformer. A Jolt test document (an object with a `testGroups` array, as used by `Tests/Jolt.Testing`) instead contains a transformer in each test's `transformer` property, and each of those is validated on its own.

## How issues are located

Jolt reports the path to the property or array element containing an issue (e.g. `$.items[0]['#foreach(@x in $.list)']`), and whether it's in the property's name or value. The server parses the document with its own position-aware JSON parser and builds the same paths, formatting each property segment with System.Text.Json (which Jolt uses), so they match exactly. Within the expression found that way, Jolt reports the span of each issue, which the server maps through any escape sequences in the JSON string:

- A syntax error covers the token where parsing failed, or the last character when the expression ended early (e.g. the `(` of an unclosed `#valueOf(`)
- An undeclared variable covers the variable (e.g. `@missing`)
- A method issue, including an unknown method, covers the method name (e.g. `#currentDateTime`)
- An unregistered transformer covers its quoted name (e.g. `'address'`)

For issues without a span (e.g. from a version of Jolt that doesn't report them), a syntax error covers the whole expression, and other issues are placed by searching the expression for the method, variable, or transformer they name, with several issues about the same name placed on successive occurrences of it.
