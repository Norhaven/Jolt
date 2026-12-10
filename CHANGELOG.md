# Change Log

All notable changes to the Jolt library (the `Jolt`, `Jolt.Json.DotNet` and `Jolt.Json.Newtonsoft` packages) are documented in this file. Changes to the VS Code extension are in [its own change log](IDE/Extensions/VSCode/jolt/CHANGELOG.md).

The documentation site, [joltlang.com](https://joltlang.com/), covers each change in more detail.

## 4.0.0

### Breaking changes

- **String literals** write a quote as two quotes (`'it''s'`) rather than escaping it with a backslash, and a backslash is an ordinary character. A backslash before a quote is reported as [JLT593](https://joltlang.com/reference/errors/jlt593/). See [string literals](https://joltlang.com/guide/syntax/#string-literals).
- **Braces in string literals** start an [interpolated expression](https://joltlang.com/guide/syntax/#interpolated-expressions), so braces meant as text are written twice (e.g. `\d{{3}}`).
- **Array patterns** in `#is`: a discard (`_`) always matches exactly one element, so `[_]` and `['test', _]` are now written `[_ in ..]` and `['test', _ in ..]`. An object or array within an array pattern is a pattern of its own rather than a value to compare. See [array patterns](https://joltlang.com/guide/pattern-matching/#array-patterns).
- **Dates and times** written as ISO 8601 strings are compared by `<`, `>`, `<=` and `>=` as moments in time (where they were reported as [JLT504](https://joltlang.com/reference/errors/jlt504/)), and by `==` and `!=` as the same moment even when written with different offsets. See [comparing dates and times](https://joltlang.com/guide/operators/#comparing-dates-and-times).
- **[`#formatDateTime`](https://joltlang.com/reference/library/formatdatetime/) and the `#add...` methods** give the same result on every machine. The add methods keep the offset a date and time was written with, rather than converting it to the machine's time zone, and dates are read in the invariant culture.
- **[`#take`](https://joltlang.com/reference/library/take/) and [`#skip`](https://joltlang.com/reference/library/skip/)** report a count that isn't a whole number as an error, where they rounded it before. `#take` with a count larger than the array takes all of it.
- **Custom methods** can't be registered with a standard library method's name, which raises [JLT589](https://joltlang.com/reference/errors/jlt589/), unless they're in a [namespace](https://joltlang.com/host/external-methods/#namespaces). Before, such a method was quietly never called. Custom methods named `all`, `count`, `first`, `last`, `union`, `intersect`, `except`, `chunk`, `abs`, `floor`, `ceiling`, `padStart`, `padEnd` or any of the other new methods below need a namespace or a new name.
- **Errors raised within a method**, including .NET errors such as a `FormatException`, are reported as [JLT541](https://joltlang.com/reference/errors/jlt541/) with the original error as its inner exception, and name the method as a transformer calls it (e.g. `foreach`) rather than by its .NET name.
- **`IMessageProvider`** has a new `TakeExecutionTraces()` method, which any class of your own that implements it needs to add.

### Language

- [Regex literals](https://joltlang.com/guide/syntax/#regex-literals), a pattern between slashes with optional flags (e.g. `/^[A-Z]{3}-\d{4}$/i`), for the pattern of [`#isRegexMatch`](https://joltlang.com/reference/library/isregexmatch/) and [`#regexReplace`](https://joltlang.com/reference/library/regexreplace/), and in `#is` patterns. Errors in them are [JLT599](https://joltlang.com/reference/errors/jlt599/) to [JLT602](https://joltlang.com/reference/errors/jlt602/).
- [Interpolated expressions](https://joltlang.com/guide/syntax/#interpolated-expressions) in string literals (e.g. `'Order {@x.id}: {@x.total}'`), with errors reported as [JLT590](https://joltlang.com/reference/errors/jlt590/) to [JLT592](https://joltlang.com/reference/errors/jlt592/).
- The [modulo operator](https://joltlang.com/guide/operators/#modulo), `%`. Dividing by zero, with `/` or `%`, is reported as [JLT587](https://joltlang.com/reference/errors/jlt587/).
- Transformers may contain comments (`// ...` and `/* ... */`), as JSONC.
- `null`, `true` and `false` can be the last element of an array literal (e.g. `[1, 'a', null]`).

### Pattern matching

See [pattern matching](https://joltlang.com/guide/pattern-matching/) for all of these.

- [Segments](https://joltlang.com/guide/pattern-matching/#segment-ranges) in array patterns match a run of elements bounded by a range (e.g. `[1, _ in .., 5]` or `[2 in ..^3, _]`), and a variable as a segment's element captures the run. Segment errors are [JLT594](https://joltlang.com/reference/errors/jlt594/) to [JLT598](https://joltlang.com/reference/errors/jlt598/).
- [Regex patterns](https://joltlang.com/guide/pattern-matching/#regex-patterns) match strings, as the whole pattern (e.g. `#is(/^order-/i)`), an array pattern's element, or an object pattern's property value. Matching stops with [JLT603](https://joltlang.com/reference/errors/jlt603/) after the [regex match timeout](https://joltlang.com/host/options/#regex-match-timeout).
- [Literal patterns](https://joltlang.com/guide/pattern-matching/#literal-patterns): a string, number or boolean on its own (e.g. `#is('active')`), and `#is(null)` for a null value.
- `#is(@value)` [captures the whole value](https://joltlang.com/guide/pattern-matching/#binding-variables-in-patterns) in an undeclared variable, to be tested with `#given` (e.g. `#is(@order) && #given(@order.total > 100)`). A property or index of a variable can't be part of a pattern, which is reported as [JLT604](https://joltlang.com/reference/errors/jlt604/).
- Numbers in patterns are compared by value, as `==` compares them, the same with either JSON library.
- Nested patterns within `#is` match correctly, and capturing the same variable twice in a pattern is reported.
- `#match` on a path that's missing from the source matches it as null, by an `#is(null)` case or else `#default()`, where it failed before.
- A property after the first in a `#match` case is reported as [JLT569](https://joltlang.com/reference/errors/jlt569/).

### Standard library

- Numbers: [`#abs`](https://joltlang.com/reference/library/abs/), [`#floor`](https://joltlang.com/reference/library/floor/) and [`#ceiling`](https://joltlang.com/reference/library/ceiling/). A value that isn't a number is reported as [JLT588](https://joltlang.com/reference/errors/jlt588/).
- Dates and times: [`#addSeconds`](https://joltlang.com/reference/library/addseconds/), [`#addMonths`](https://joltlang.com/reference/library/addmonths/), [`#addYears`](https://joltlang.com/reference/library/addyears/), [`#toEpoch`](https://joltlang.com/reference/library/toepoch/) and [`#ticksBetween`](https://joltlang.com/reference/library/ticksbetween/).
- Arrays: [`#all`](https://joltlang.com/reference/library/all/), [`#count`](https://joltlang.com/reference/library/count/), [`#first`](https://joltlang.com/reference/library/first/), [`#last`](https://joltlang.com/reference/library/last/), [`#chunk`](https://joltlang.com/reference/library/chunk/), [`#union`](https://joltlang.com/reference/library/union/), [`#intersect`](https://joltlang.com/reference/library/intersect/) and [`#except`](https://joltlang.com/reference/library/except/). [`#indexOf`](https://joltlang.com/reference/library/indexof/) also takes a condition lambda.
- Strings: [`#padStart`](https://joltlang.com/reference/library/padstart/), [`#padEnd`](https://joltlang.com/reference/library/padend/), [`#encodeAsBase64`](https://joltlang.com/reference/library/encodeasbase64/), [`#encodeAsUrlSafeBase64`](https://joltlang.com/reference/library/encodeasurlsafebase64/), [`#encodeAsUrl`](https://joltlang.com/reference/library/encodeasurl/), [`#decodeFromBase64`](https://joltlang.com/reference/library/decodefrombase64/) and [`#decodeFromUrl`](https://joltlang.com/reference/library/decodefromurl/).
- Each method's [reference page](https://joltlang.com/reference/library/) gives the types of value its parameters accept and the types it returns.
- [`#contains`](https://joltlang.com/reference/library/contains/), [`#indexOf`](https://joltlang.com/reference/library/indexof/) and [`#distinct`](https://joltlang.com/reference/library/distinct/) compare numbers by value (so `2.0` finds a `2`), including within objects and arrays, the same with either JSON library.

### Hosting

- Custom methods can be registered in a [namespace](https://joltlang.com/host/external-methods/#namespaces), with `[JoltExternalMethod(Namespace = "acme")]` or `MethodRegistration.WithNamespace("acme")`, and called by their qualified name (e.g. `#acme.padStart(...)`). A namespaced method may share a standard library method's name. An invalid namespace is reported as [JLT605](https://joltlang.com/reference/errors/jlt605/), and a name alone that methods in several namespaces have as [JLT606](https://joltlang.com/reference/errors/jlt606/).
- [Evaluation observers](https://joltlang.com/host/options/#evaluation-observers) (`JoltOptions.WithEvaluationObserver` and `IEvaluationObserver`) report what each expression, and each part of one, evaluated to and how long it took.
- A [regex match timeout](https://joltlang.com/host/options/#regex-match-timeout) (`JoltOptions.WithRegexMatchTimeout`), one second by default.
- A transformer can be [shared between threads](https://joltlang.com/host/thread-safety/), including with execution tracing or an evaluation observer enabled. Method calls no longer open execution trace scopes, or write their arguments as text, unless tracing is enabled.
- `IMessageProvider.TakeExecutionTraces()` [gives the traces collected so far and clears them](https://joltlang.com/host/execution-tracing/#taking-traces), so a traced transformer doesn't keep every trace for as long as it lives.
- The [error code reference](https://joltlang.com/reference/errors/) explains each error code, what causes it, and how to fix it.

### Fixes

- `#includeIf` without `into` no longer evaluates its own property name again, endlessly.
- `#sum`, `#max` and `#min` work with whole and decimal numbers mixed in an array made by the transformer (e.g. `[1.5, 3]`) with System.Text.Json.
- Date and time strings within arrays and objects that methods create (e.g. with `#where`, `#chunk`, `#groupBy` and `#append`) are kept as they were written, where Newtonsoft.Json rewrote them in the machine's time zone.
- `#append` combines two objects with string properties with System.Text.Json, where it raised an error from .NET.
- An array literal with something other than `,` or `]` after an element (e.g. `[ 1 2 ]`) is reported as [JLT133](https://joltlang.com/reference/errors/jlt133/), where validating it never finished.
- An execution trace scope within another no longer stops the timing of the scopes around it.

### VS Code extension

The extension (version 3.0.0) includes this version of the library, and adds:
- support for `.jolt.jsonc` transformers;
- inlay hints and hover showing what each expression evaluated to in the preview;
- links from each problem to its error code page;
- snippets for `#match` cases;
- type information in hover and signature help;
- completions, quick fixes and the rest for custom method namespaces.

See [its change log](IDE/Extensions/VSCode/jolt/CHANGELOG.md) for details, and the [VS Code extension](https://joltlang.com/getting-started/vscode-extension/) page for how to use it.
