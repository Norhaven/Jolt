# Change Log

All notable changes to the Jolt Language extension will be documented in this file.

### Unreleased

- The included Jolt library reports each property after the first one in a case of a `#match` block (e.g. the `#default()` of `{ "#is(string)": "'text'", "#default()": "'other'" }`) as `JLT569`, since a case can only have a single property, whose name uses `#is` and/or `#given` and whose value is the result. Those properties are ignored, as they always were when the transformer runs, and are no longer validated as if they were cases
- Typing the opening `{` of a case in a `#match` block offers snippets for the case: `#is`, `#given`, or `#is && #given` (e.g. `"#is(pattern) && #given(condition)": "value"`), with placeholders to tab through for the pattern, the condition and the string value, and then to just after the case's closing `}`, where a comma can be typed to add another case. They're also offered when completing a property name there (e.g. `"#i`), The snippets for statements such as `#foreach`, which can't be written in a case, are no longer offered anywhere in one
- The included Jolt library has regex literals, a pattern between slashes with optional flags (e.g. `"#isRegexMatch($.code, /^[A-Z]{3}-\\d{4}$/i)"`), as the pattern of `#isRegexMatch` and `#regexReplace`, or in an `#is` match case, where it matches a string value, either as the whole pattern (e.g. `"#is(/^order-/i)"`) or as an element of an array pattern, a segment's element or a property's value in an object pattern (e.g. `"#is({ 'id': /^ORD-/ })"`). Braces and quotes in them are written once, so a pattern such as `\d{3}` no longer needs its braces doubled as it does in a string literal, and only JSON's escaping of backslashes is needed. A `/` starts one only straight after a `(`, `,`, `[` or `:`, so a division is read as before. The flags are `i`, `m`, `s`, `x` and `n`. The pattern is checked as the transformer is validated: a literal without its closing `/` is reported as `JLT599`, an unknown or repeated flag as `JLT600`, a pattern that isn't valid as `JLT601`, and a regex literal anywhere other than a parameter that takes a pattern as `JLT602`. Matching stops with `JLT603` if it takes longer than the regex match timeout, one second by default. Regex literals are colored, signature help and the other features skip over them as they do string literals, and hover lists `regex` among the types such a parameter accepts (e.g. `pattern: string | regex`)
- The included Jolt library's `#is` can capture the whole value in a variable that isn't declared yet (e.g. `#is(@order)`), which matches any value, so that a `#given` later in the same case can test it (e.g. `"#is(@order) && #given(@order.total > 100)"`) or a last case can use it. A declared variable is matched as its value would be if it were written in its place. A property or index of a variable (e.g. `#is(@x.total)` or `#is(@x[0])`) can't be a pattern or part of one, which is reported as `JLT604`
- The included Jolt library's `#match` no longer fails on a path that's missing from the source, which it matches as null: by an `#is(null)` case, if there's one, or else by `#default()`
- The included Jolt library's `#is` matches a string, number or boolean literal on its own (e.g. `{ "#is('active')": "'Active'" }` or `#is(2)`), comparing it as a literal within an array or object pattern is compared: strings by their exact text, numbers by value, and never a value of another type. `#is(null)` matches a null value, which it never did before
- Hover and signature help for the included Jolt library's methods show the types of value each argument accepts and the types of value the method returns in its signature (e.g. `#padStart(value: string | number, length: integer, padding?: string | number): string`), as read from the Jolt library itself, in place of a separate line giving the method's C# return type
- Transformers can be written in `.jolt.jsonc` files, which may have comments (`// ...` and `/* ... */`). Every feature works in them as it does in `.jolt.json` files, which are kept to strict JSON, with any comments in them reported as errors. Comments are colored, and **Toggle Line Comment** and **Toggle Block Comment** add them
- Preview input files can be written as JSONC (`.input.jsonc`), with the output expected from them saved as `.expected.jsonc`
- The `jolt.files.createAsJsonc` setting (off by default) creates new transformers and input files as JSONC (`.jolt.jsonc` and `.input.jsonc`)
- Each problem's code (e.g. `JLT562`) in the editor and the Problems panel links to its page in the [error code reference](https://joltlang.com/reference/errors/), which explains what it means and how to fix it
- The included Jolt library reports an array literal with something other than `,` or `]` after an element (e.g. `[ 1, ) ]` or `[ 1 2 ]`) as `JLT133`, where validating it never finished before
- The included Jolt library has a modulo operator, `%` (e.g. `"#valueOf($.count) % 2 == 1"`), with the same precedence as `*` and `/`, which is colored as the other math operators are, and which the refactorings parenthesize around as they do them
- The included Jolt library reports dividing by zero, with `/` or `%`, as `JLT587`, where the preview showed an unrelated error from .NET before
- While a transformer's preview is open, each expression shows what it evaluated to in the latest run and how long it took, as an inlay hint after it (e.g. `= 42 · 0.3 ms`, or `×12 = 10, … · 3.1 ms` in a loop). Hovering over an expression, or a method call, variable, path or operator within it, shows its values and times, and the preview lists the slowest expressions. The `jolt.preview.intermediateValues` setting shows the parts of expressions as well (`all`), or none (`off`). A Jolt library set with `jolt.library.path` needs to be of a version with evaluation observers for the language server to use it
- The included Jolt library has `#abs`, `#floor` and `#ceiling` for numbers (e.g. `"#ceiling(#valueOf($.items) / 10)"`), with completions, hover and coloring. `#floor` and `#ceiling` give whole numbers, and a value that isn't a number is reported as `JLT588`
- The included Jolt library has `#addSeconds`, `#addMonths` and `#addYears`, alongside `#addMinutes`, `#addHours` and `#addDays`, with completions, hover and coloring. Months and years are added as .NET adds them, so a month after January 31 is the last day of February, and they must be whole numbers
- The included Jolt library has `#toEpoch`, which gives a date and time as a Unix epoch time in whole seconds, taking one without an offset to be in UTC, with completions, hover and coloring
- **Breaking:** the included Jolt library compares two ISO 8601 date and time strings (e.g. `2024-01-15`, `2024-01-15T10:30:00` or `2024-01-15T12:30:00+02:00`) with `<`, `>`, `<=` and `>=` as the moments in time they represent (e.g. `"#where($.orders, @o: @o.placed >= '2024-01-01')"`), taking one without an offset to be in UTC, where it was reported as `JLT504` before. `==` and `!=` treat two such strings as equal when they're the same moment, so `'2024-01-15T10:30:00Z'` equals `'2024-01-15T12:30:00+02:00'`, where they were compared by their text alone before. Other strings are compared as they were, by their text for equality, and ordering them is still `JLT504`
- The included Jolt library keeps date and time strings within the arrays and objects that methods such as `#where`, `#chunk`, `#groupBy` and `#append` create as they were written, where with Newtonsoft.Json they were rewritten in the machine's time zone (e.g. `2024-01-20T08:00:00+01:00` became `2024-01-20T00:00:00-07:00`), and one without an offset gained one
- The included Jolt library's `#append` combines two objects with string properties, where with System.Text.Json it raised an error from .NET
- The included Jolt library has `#padStart` and `#padEnd`, which pad a string to a length with a space or the given padding, repeated and cut off to fit (e.g. `"#padStart($.id, 5, '0')"` gives `00042`), and `#encodeAsBase64`, `#encodeAsUrlSafeBase64` and `#encodeAsUrl`, which encode a string's UTF-8 bytes as Base64, as URL-safe Base64 without padding (as JSON web tokens use), or percent-encode it for use in a URL as RFC 3986 specifies (so a space is `%20`), and `#decodeFromBase64` and `#decodeFromUrl`, which decode them back to text (`#decodeFromBase64` also decodes URL-safe Base64, as JSON web tokens use, and Base64 without its `=` padding), with completions, hover and coloring. Each also accepts a number, as its digits. Decoding text that isn't valid Base64, a `%` without two hexadecimal digits after it, or bytes that aren't UTF-8 text is an error, and `#decodeFromUrl` keeps a `+` as it is
- **Breaking:** the included Jolt library's `#formatDateTime` and `#addSeconds`, `#addMinutes`, `#addHours`, `#addDays`, `#addMonths` and `#addYears` read dates and times as `#toEpoch` and `#ticksBetween` do, so their results are the same on every machine. The add methods keep the offset a date and time was written with (`2024-01-15T10:30:00Z` plus a day is `2024-01-16T10:30:00.0000000Z`, and `+05:00` stays `+05:00`), where they converted it to the machine's time zone before, and give one without an offset back without one, as before. `#formatDateTime` formats a date and time at the offset it was written with, or in UTC without one, and gives names such as months in English whatever the machine's culture. Both read dates in the invariant culture, so `01/02/2024` is the 2nd of January on every machine. A value that isn't a date and time, or a result outside of the supported range, is reported as an error naming the reason
- The included Jolt library has `#ticksBetween`, which gives the number of ticks between two date and time strings as a non-negative whole number, whichever comes first, taking one without an offset to be in UTC, with completions, hover and coloring (e.g. `"#ticksBetween($.start, $.end)"`). The date and times can come from a literal, a variable, a path or an expression, and one that isn't a valid date and time is an error
- The included Jolt library has `#all` and `#count`, which take a condition lambda, and `#first` and `#last`, which take an optional one, for arrays (e.g. `"#count($.orders, @x: @x.total > 10)"`), with completions, hover and coloring. A custom method named `all`, `count`, `first` or `last` needs to be renamed (see below)
- The included Jolt library's `#indexOf` also takes a condition lambda in place of the value to find, giving the index of the first array element that matches it (e.g. `"#indexOf($.orders, @x: @x.total > 10)"`), or -1 when none does
- The included Jolt library raises `JLT589` when a custom method is registered with the name of a standard library method (its alias, or its method name when it has none), where a transformer quietly called the standard library method before. A `methods.json` entry or preview mock with such a name says so
- The included Jolt library interpolates expressions in string literals: an expression between `{` and `}` is evaluated and its value takes its place in the text (e.g. `"#select($.orders, @x: 'Order {@x.id}: {@x.total}')"`). A brace meant as text is written twice (`{{` and `}}`), so a string literal that had braces as text, such as a regular expression's `\d{3}`, needs them doubled (`\d{{3}}`). Empty braces, or more than one expression between them, are reported as `JLT591`, a `{` that's never closed as `JLT590`, and a single `}` of text as `JLT592`. The expressions are colored as expressions, doubled braces as escapes, and hover, completions, Go to Definition, rename, semantic highlighting, the refactorings and the preview's values all work within them
- **Breaking:** the included Jolt library writes a quote in a string literal as two quotes (`'it''s'`) rather than escaping it with a backslash (`'it\'s'`), and a backslash is text like any other character, so a string literal can end in one (`'C:\'`, where it was `'C:\\'`). Only JSON's own escaping of backslashes is needed, so `'\d+'` is written `"'\\d+'"` in a transformer, as before. A backslash before a quote with more text after it (e.g. `'it\'s'`) is reported as `JLT593`, which says to double the quote. Doubled quotes are colored as escapes, and **Inline variable** doubles the quotes and braces of text it makes into a string literal, where it didn't inline text with them before
- **Breaking:** in the included Jolt library's `#is` array patterns, a discard (`_`) always matches exactly one element, so `[_, _]` matches only arrays of two elements. Before, a discard at the end matched one or more elements, so patterns like `[_]` and `['test', _]` are now written `[_ in ..]` and `['test', _ in ..]`. An object or array within an array pattern is now a pattern of its own rather than a value to compare, so `[{ 'a': _ }]` matches an array of one object with an `a` property, and `[{ 'a': 1 }]` matches `[{ "a": 1, "b": 2 }]`, where it didn't before
- The included Jolt library's `#is` array patterns have segments, which match a run of one or more elements: an element followed by `in` and a range, such as `_ in ..` or `2 in ..^3` (e.g. `[1, 2 in ..^3, _, 5, 6]` matches `[1, 2, 2, 2, 2, 9, 5, 6]`). The range bounds the run by indexes into the array, a start left out is where the previous part ended, and an end left out is as far as the rest of the pattern allows, so `[_ in .., 3, _ in ..]` finds a 3 anywhere between the ends. A variable as the element captures the run as an array (e.g. `[1, @rest in ..]`). Validation reports a segment whose bounds can never line up with the rest of its pattern as `JLT594`, one used outside an `#is` array pattern as `JLT595`, and an `in` without a range as `JLT596`. A range after a variable's `in` anywhere else (e.g. `#foreach(@x in 1..3)`) is reported as `JLT597`. A variable within a segment's nested pattern (e.g. the `@name` of `[{ 'name': @name } in ..]`) is reported as `JLT598`, since it would be captured once for each element of the run and keep only the last one's value, unless the segment's range can be shown to cover exactly one element (e.g. `{ 'name': @name } in 0..1`)
- The included Jolt library's `#is` patterns compare numbers by value, as `==` does, the same with either JSON library. A number in an object pattern no longer matches a different one that rounds to it (e.g. `{ 'a': 2 }` matched `{ "a": 2.5 }`), and one in an array pattern matches the same number written another way (e.g. `[1, _]` matches `[1.0, 2]`), where that depended on the JSON library before
- The included Jolt library's `#contains`, `#indexOf` and `#distinct` compare values as `#union`, `#intersect` and `#except` do, with numbers equal by value (e.g. `#contains($.ids, 2.0)` finds a `2`), including within objects and arrays, the same with either JSON library. Before, whether `1` and `1.0` were equal depended on the JSON library, and `#distinct` could keep duplicate objects with Newtonsoft
- The included Jolt library has `#union`, `#intersect` and `#except`, which combine two arrays as sets into a new array without changing either one (e.g. `"#except($.invited, $.replied)"`), with completions, hover and coloring. Elements are compared by their JSON values, with numbers equal by value as with `==`, including within objects and arrays (so `{ "a": 1 }` and `{ "a": 1.0 }` are equal), and each one is in the result only once. A custom method named `union`, `intersect` or `except` needs to be renamed
- The included Jolt library has `#chunk`, which splits an array into arrays of at most the given size, with any elements left over in the last one (e.g. `"#chunk($.orders, 10)"`), with completions, hover and coloring. The size can be a literal, a variable, a path or an expression, and must be a whole number of at least 1
- **Breaking:** the included Jolt library's `#take` and `#skip` report a count that isn't a whole number (e.g. `1.5`) as an error, where they rounded it before. A whole number written with a decimal point (e.g. `2.0`) still works, and `#take` with a count larger than an array can hold takes all of it, where it was an error before
- The included Jolt library reads `null`, `true` and `false` as the last element of an array literal (e.g. `[1, 'a', null]`), which was reported as an error before
- The included Jolt library's `#sum`, `#max` and `#min` work with whole and decimal numbers mixed in an array made by the transformer, such as an array literal (`[1.5, 3]`) or the results of a lambda (`#sum($.items, @x: @x.price)`), where the preview showed a `JLT541` with an error from .NET before. Arrays read from the input already worked
- An expression that failed within a method call shows the code of the innermost Jolt error in its inlay hint (e.g. `⚠ JLT521` rather than the `JLT541` that only says which method failed), and hovering over it, or over its hint, also shows each error within the method's error with its code and message
- The included Jolt library names a method that raised an error by the name a transformer calls it (e.g. `foreach`) rather than its .NET name, and reports an error from .NET within a method (e.g. a `FormatException`) as `JLT541` with that error within it, where it was reported as a .NET error of its own before

### 2.1.0

- Semantic highlighting for methods and variables, which tells custom methods apart from standard library methods (updating when a `methods.json` file is saved), and lambda parameters, loop items, aliases, and pattern captures apart from declared variables. It keeps the contributed colors in the default themes, and also colors Jolt in other themes that support semantic highlighting
- Hover, Go to Definition, and semantic highlighting recognize piped methods written without their `#` (e.g. `->toUpperCase()`)
- Preview mocks can return a value for particular arguments, with a `cases` list of `args` and the value that each `returns`, falling back to the mock's own `returns`. A call that no case matches reports its arguments, ready to copy into a new case
- **Jolt: Validate All Transformers** lists the problems in every transformer in the workspace, including those that aren't open, and keeps them up to date as they change. The `jolt.validation.allTransformers` setting does this without the command
- The preview's output can be saved as the one expected from its input file (`.jolt/<transformer>/<name>.expected.json`), after which the preview says whether each run matches it, compared as JSON, and can show the differences side by side
- JSON Paths are completed with the properties found in the transformer's input files, hovering over a path shows its value in each of them, and a path that none of them have a value at is pointed out (which the `jolt.preview.reportMissingPaths` setting turns off)
- Points out when the workspace's .NET projects use another version of the Jolt package than transformers are validated with, and can validate and preview with the projects' version from the NuGet package cache, or any other Jolt library of the same major version, with the new `jolt.library.path` setting. The language status shows which library is used
- Go to Definition, links, and hover for the transformer names in `#transformWith()` calls, which open the transformer named after it, or the file that a `methods.json` file gives for it with `{ "name": ..., "path": ... }`
- The preview runs the transformers that `#transformWith()` calls along with the previewed one, found in the same way, using its input file's mocks, and runs again as they change
- Refactorings that convert a method call between a nested call and a pipe, extract an expression to a variable (which can be renamed straight away), and inline a variable. Those that would change what the transformer does are shown in the Refactor menu with the reason. Expressions are read with the Jolt library's own tokenizer, through the language server
- **Jolt: New Transformer** creates a transformer with a sample input file and opens its preview, from the Command Palette, **File > New File...**, or a folder in the Explorer
- A **Get Started with Jolt** walkthrough, also opened by its command
- **Jolt: Try Refactorings** opens an unsaved sample transformer with the Refactor menu open, to try the refactorings on (also from the walkthrough)
- The included Jolt library reads `\'` within a string literal as a quote that's part of the string (e.g. `"#valueOf($.name) == 'O\\'Brien'"`) and `\\` as a single backslash (so `'C:\\'` ends in one), and accepts an empty string literal (`''`), which validation and the preview use. A library set with `jolt.library.path` reads them as its own version does
- Projects are looked for again when a folder is created and when VS Code's window gets the focus back, so that one created in a new folder (e.g. by `dotnet new console -o App`) is found even when the file watcher misses it
- **Jolt: Create Methods File** creates a `.jolt/methods.json` file listing the custom methods (with parameters inferred from their calls) and transformers that a folder's transformers use but no methods file lists, or adds them to the folder's existing one

### 2.0.0

- Uses Jolt 3.0.0
- Preview of a transformer's output for an input file, which runs again as either of them changes. Input files are kept in `.jolt/<transformer>/<name>.input.json` next to the transformer, and can mock the values that custom methods return. Code lenses at the top of the preview switch to another input file or create a new one
- Colorization now applies to the Dark Modern, Dark+, Light Modern, and Light+ themes in newer versions of VS Code
- The pipe operator `->` and the new null-conditional pipe operator `?->` are colored as a single operator

### 1.5.0

- Upgraded Jolt library used to 2.5.0

### 1.4.0

- Signature help for library and custom method arguments, also shown by `Ctrl+Space` alongside completions
- Variable hover showing where a variable is declared
- Go to Definition for variables and custom methods
- Rename, Find All References, and occurrence highlighting for variables
- Snippets for `#foreach`, `#using`, `#match`, and variable declarations, offered where a property would go
- Likely misspellings of standard library methods (e.g. `#valeuOf`) are reported as warnings, with a quick fix, even without a `.jolt/methods.json` file
- Quick fixes for unknown methods (similar names, or adding the method to a `.jolt/methods.json` file) and undeclared variables (similar names, or declaring the variable)
- Method hover and Go to Definition no longer match method names within string literals
- JSON escape sequences within string literals (e.g. `'it\\'s'`) are now read as Jolt reads them by completions, signature help, and variable scoping
- Document formatting and range formatting
- Outline and breadcrumbs for transformers
- Language status items for validation, the applicable `.jolt/methods.json` files, and the included Jolt version
- The included Jolt version is shown in standard library method hover documentation
- Standard library metadata is regenerated from Jolt when the extension is packaged (updated to Jolt 2.4.3)
- Restart Language Server and Show Language Server Output commands
- Show Output, Retry, and Disable Validation actions when the language server can't be started
- Supports VS Code 1.101 and later (previously 1.138), so that editors based on older versions of VS Code can install it from Open VSX

### 1.3.0

Larger release for method metadata and a Jolt Language Server. This includes:
- Optional custom method return types (in `.jolt/methods.json` files)
- On-Hover documentation for C# return types
- On-Hover documentation for library and custom method lambda parameters 
- Syntax validation using the Jolt library within the Jolt Language Server

### 1.2.0

Targeted release for custom method support. This includes:
- Custom method definition files (i.e. `.jolt/methods.json`)
- Code completion support for custom methods in these files
- On-Hover documentation for custom methods

### 1.1.0

Followup release of the Jolt language extension. This includes:
- Method completions
- Variable completions
- On-Hover documentation

### 1.0.0

Initial release of the Jolt language extension. This includes:
- Language syntax colorization within `*.jolt.json` files.