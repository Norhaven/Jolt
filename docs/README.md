# Jolt documentation site

The source for https://norhaven.github.io/Jolt/, built with [Astro Starlight](https://starlight.astro.build).

```sh
npm install
npm run dev      # http://localhost:4321/Jolt/
npm run build    # static site in dist/
```

| What | Where |
| ---- | ----- |
| Guide, host-integration and reference pages | `src/content/docs/` |
| Library method metadata and examples | `data/methods.yaml` |
| Extra prose for one method | `data/method-details/<methodName>.md` |
| Error code explanations and examples | `data/error-codes.yaml` |
| Jolt syntax highlighting | `src/grammars/` |
| Sidebar | `astro.config.mjs` |

The [playground](https://norhaven.github.io/Jolt/playground/) needs its WebAssembly engine built once (requires the .NET 10 SDK):

```sh
npm run engine   # dotnet publish playground/ and copy it into public/playground/engine/
```

| What | Where |
| ---- | ----- |
| Playground engine (.NET → WebAssembly) | `playground/` |
| Playground page and editors | `src/components/playground/`, `src/content/docs/playground.mdx` |
| Worker hosting the engine | `public/playground/engine-worker.js` |

Library pages under `src/content/docs/reference/library/` are generated from `data/methods.yaml` before every `dev` and `build` (`npm run generate` to do it by hand). They're gitignored; don't edit them.

Generating also checks `methods.yaml` against the engine's library methods (from `IDE/Extensions/VSCode/jolt/src/data/library-methods.json`, which `IDE/Tools/Jolt.LanguageMetadata` builds from the Jolt assembly). A method that's undocumented, unknown, or marked unsafe differently fails generation; a different `validIn` is a warning.

Examples in `methods.yaml` that have `source`, `transformer` and `output` are also exported to `src/generated/doc-examples.json`. `DocExampleTests` in `Tests/Jolt.Testing.Harness` runs them against the engine with both JSON libraries, so run `npm run generate` before `dotnet test`.

Error code pages under `src/content/docs/reference/errors/` are generated the same way, from `data/error-codes.yaml` and the codes and messages in `Jolt/Exceptions/`. A code that's undocumented or doesn't match the source fails generation. Examples with `source` and `transformer` are exported to `src/generated/error-examples.json`, which `ErrorExampleTests` runs to check that each one raises its code. The VS Code extension links each problem to its code's page, so keep the `reference/errors/<code>/` URLs stable.

Deployment: `.github/workflows/docs.yml` builds and publishes on every push to `main` that touches `docs/`. Set **Settings → Pages → Source** to **GitHub Actions** once.
