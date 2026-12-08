---
title: Syntax
description: The rules every Jolt expression follows, and where expressions can appear in a transformer.
sidebar:
  order: 1
---

A transformer is ordinary JSON. Jolt looks for **expressions** inside its property names and string values, evaluates them against the source document, and writes the results to the output.

## The building blocks

| Token | Meaning | Example |
| ----- | ------- | ------- |
| `#name(...)` | A [method call](../methods-and-piping/). Names are case-sensitive. | `#valueOf($.a)` |
| `$...` | A JSON Path into the source document | `$.order.items` |
| `@name` | A [range variable](../variables/) | `@total` |
| `'text'` | A [string literal](#string-literals), which is always text, even when it looks like a path (e.g. `'$.a'`), except for any [expressions between `{` and `}`](#interpolated-expressions) | `'hello {@name}'` |
| `/pattern/` | A [regex literal](#regex-literals), the pattern of a method such as `#isRegexMatch`, or of a match case in `#is` | `/^\d{3}$/i` |
| `->` | [Pipe](../methods-and-piping/#piping) a value into a method's first parameter | `@x->#length()` |
| `?->` | [Pipe](../null-handling/) a value only when it isn't null, otherwise skip the rest of the chain | `@x.name?->#trim()` |
| `@x: ...` | A [lambda](../lambdas/) | `@x: @x.price > 10` |
| `a..b`, `^n` | A [range](../indexing-and-slicing/) | `@text[1..3]` |
| `into` | Names the output of a property-name construct | `#foreach(@x in $.a) into 'b'` |

Operators (`+ - * / == != < > <= >= && || ! ??`) are covered in [operators](../operators/).

## One expression per string

Each property name or value that contains an expression must hold exactly one complete expression. All of these are parse errors:

| Expression | Problem |
| ---------- | ------- |
| `#valueOf($.a))` | Leftover closing parenthesis |
| `#valueOf($.a) @b` | Two expressions with no operator between them |
| `#valueOf($.a) ==` | An operator with nothing after it |

## String literals

A string literal is text between single quotes, such as `'hello'`, and may be empty (`''`). A quote or a brace that's part of the text is written twice: `''` for `'`, `{{` for `{` and `}}` for `}`. A backslash is text like any other character, so `'\d+'` is the text `\d+`, though the transformer's JSON needs it written as `\\`, as it does for any backslash in a JSON string:

```jolt
{
    "isOBrien": "#valueOf($.name) == 'O''Brien'",
    "folder": "('C:\\temp\\')",
    "braces": "('{{ and }}')"
}
```

These give `true` for an `O'Brien`, `C:\temp\`, and `{ and }`.

:::note
In earlier versions of Jolt, a backslash escaped a quote or a backslash in a string literal (`'it\'s'` and `'C:\\'`). Those are now written `'it''s'` and `'C:\'`. A string literal that still has a backslash before a quote with more text after it, such as `'it\'s'`, is reported as [`JLT593`](../../reference/errors/jlt593/).
:::

### Interpolated expressions

An expression between `{` and `}` in a string literal is evaluated, and its value takes its place in the text:

```jolt
{
    "greeting": "('Hello {$.customer.name}!')",
    "summary": "('{#length($.items)} items for {$.customer.name}')",
    "labels": "#select($.items, @x: '{@x.sku} x {@x.quantity * 2}')"
}
```

A value is only an expression when it starts with one of `#`, `@`, `(`, `[`, `{` or `!`, so a value that's only a string literal goes in parentheses, as `greeting` and `summary` do. Without them, it's written out as the text it is, quotes and braces included.

Each value is written as text like this:

| Value | Written as |
| ----- | ---------- |
| Text | As it is |
| A number | As it's written in JSON, e.g. `3` or `1.5` |
| A boolean | `true` or `false` |
| Null, or a missing path | Nothing |
| An object or array | Its JSON, e.g. `{"a":1}` or `[1,2]` |

Any expression can go between the braces, including method calls, operators, variables, and string and object literals of their own, whose quotes and braces don't end it. For example, `'Tags: {#joinWith($.tags, ', ')}'` joins the tags with a comma.

Braces meant as text are written twice, including those of a regular expression, such as `'\d{{3}}'` for `\d{3}`, which a [regex literal](#regex-literals) avoids. So `'{{@x}}'` is the text `{@x}`, and `'{{{@x}}}'` is the value of `@x` in braces. Within the expression itself, braces aren't doubled, so `'{ { 'a': 1 }}'` ends an object literal and then the expression.

Braces that are empty or hold more than one expression are an error ([`JLT591`](../../reference/errors/jlt591/)), as are a `{` that's never closed ([`JLT590`](../../reference/errors/jlt590/)) and a `}` of text that isn't doubled ([`JLT592`](../../reference/errors/jlt592/)).

## Regex literals

A regex literal is a regular expression between slashes, such as `/^\d{3}$/`, which can be given as the pattern of [`#isRegexMatch`](../../reference/library/isregexmatch/) and [`#regexReplace`](../../reference/library/regexreplace/), or in a match case's pattern in [`#is`](../pattern-matching/#regex-patterns) to match a string, either as the whole pattern or as part of an array or object pattern. Its pattern is written as .NET reads it: unlike in a string literal, braces and quotes are written once and never start an interpolated expression. A backslash still needs writing as `\\` in the transformer's JSON, as it does in any JSON string:

```jolt
{
    "isCode": "#isRegexMatch($.code, /^[A-Z]{3}-\\d{4}$/)",
    "isYes": "#isRegexMatch($.answer, /^(y|yes)$/i)",
    "digitsOnly": "#regexReplace($.phone, /\\D/, '')"
}
```

For a `code` of `ABC-1234`, an `answer` of `Yes` and a `phone` of `(555) 123-4567`, these give `true`, `true` and `5551234567`.

A `/` that's part of the pattern is written with a backslash before it (`\/`, or `\\/` in JSON), unless it's within a character class, such as `[/]`. A literal can't be empty (`//`).

The letters after the closing `/` are its flags, in any order:

| Flag | Meaning |
| ---- | ------- |
| `i` | Ignore case, by the rules of no particular culture |
| `m` | Multiline: `^` and `$` match at the start and end of each line |
| `s` | Single line: `.` matches a newline too |
| `x` | Ignore whitespace in the pattern, and allow comments after `#` |
| `n` | Explicit capture: only named groups, such as `(?<year>\d{4})`, capture |

A `/` starts a regex literal only straight after a `(`, `,`, `[` or `:`, where it can't be a division, so `#valueOf($.total) / 2` still divides. A regex literal isn't a JSON value, so it can only be the argument for a parameter that takes a pattern, which lists `regex` among the types it accepts, or part of a pattern in `#is`. Anywhere else, such as an index (`@x[/a/]`), an element of an array literal that isn't a pattern, or a property's value, it's an error ([`JLT602`](../../reference/errors/jlt602/)). A pattern built from the source as the transformer runs is given as a string instead, such as `#isRegexMatch($.code, $.pattern)`.

The pattern is checked when the expression is parsed, so a pattern that isn't valid is reported before the transformer runs ([`JLT601`](../../reference/errors/jlt601/)), as are a literal without its closing `/` ([`JLT599`](../../reference/errors/jlt599/)) and a flag that isn't one of these ([`JLT600`](../../reference/errors/jlt600/)). Matching a pattern, whether a regex literal or a string, stops with [`JLT603`](../../reference/errors/jlt603/) if it takes longer than the [regex match timeout](../../host/options/#regex-match-timeout), which is one second unless the host sets another.

## Where expressions appear

Where an expression sits decides what it can do.

**Property values** produce the output value for that property. Most library methods are used here.

```jolt
{ "total": "#sum($.items, @x: @x.price)" }
```

An expression that's an element of an array works the same way, and its result takes the element's place. Other elements stay where they are:

```jolt
{ "summary": [ "total", "#sum($.items, @x: @x.price)", "#length($.items)" ] }
```

With [loose error handling](../error-handling/), an element whose expression fails becomes null, so that the elements after it keep their positions.

**Property names** declare variables or introduce constructs that shape the output, such as `#foreach`, `#using`, `#match`, and `#includeIf`. The `into` keyword names the resulting property, or stores it in a variable.

```jolt
{
    "@discount": "#valueOf($.discount)",
    "#foreach(@x in $.items) into 'lines'": [ { "sku": "@x.sku" } ]
}
```

**Statements** are array elements inside a [`#using` block](../using-blocks/) that modify a document in place: `#setAt`, `#removeAt`, and `#when`.

**Match cases** are property names inside a [`#match`](../pattern-matching/) block: `#is`, `#given`, and `#default`.

Each method's reference page lists where it's valid under **Valid in**.

The arguments of a method in a property name are values, so any method you call inside them only needs to be valid in a property value:

```jolt
{
    "#includeIf(#exists($.discount)) into 'discount'": {
        "amount": "#valueOf($.discount)"
    }
}
```

## JSON paths

A path starts at `$` and selects a value from the source document. Everything inside square brackets is part of the path, so names and filters can contain spaces, commas and parentheses:

```jolt
{
    "simple": "#valueOf($.order.items[0].sku)",
    "bracketedName": "#valueOf($['some name'])",
    "filtered": "#valueOf($.order.items[?(@.sku == 'abc')].price)"
}
```

Outside of square brackets, a path ends at whitespace or at anything that can follow a value, such as `,`, `)`, `]`, `}` or an operator. That means `($.price*2)` and `[$.first,$.second]` work without spaces. Paths follow [RFC 9535](https://www.rfc-editor.org/rfc/rfc9535) with either JSON library, so a negative index counts from the end of an array, and a filter uses `match()` or `search()` for regular expressions. A name after a dot can only contain letters, digits and underscores, and can't start with a digit. Any other name needs bracket notation, such as `$['first-name']`, `$['1st']` or `$['a+b']`, and so does one within a filter: `$.items[?(@['unit-price'] > 1)]`.

A path with a name after a dot that needs brackets throws error `JLT586`, which says how to write it. That includes a subtraction without spaces, since `($.price-1)` is read as the name `price-1`, so write `($.price - 1)` instead. Any other path that can't be parsed throws error `JLT581`. Validating the transformer reports both.

### Paths that can match several values

A path with a wildcard, filter, slice, union or recursive descent can match several values, so it always gives an array, even if there's only one match or none:

| Path | Result |
| ---- | ------ |
| `$.items[0].sku` | The value, or null if it's missing |
| `$.items[*].sku` | An array of every match |
| `$.items[?(@.sku == 'abc')].price` | An array, with one element if one item matches |
| `$.items[?(@.price > 9000)]` | An empty array if nothing matches |

With no matches, [`#exists`](../../reference/library/exists/) gives false and [`#isMissing`](../../reference/library/ismissing/) gives true. [`#using`](../using-blocks/) needs an object, so it needs a path to one value, such as `$.items[0]`.

The path that [`#foreach`](../../reference/library/foreach/) loops over is searched for in the current loop element first, and then outward through any enclosing loops to the source document. For a path that can match several values, a source without any matches is passed over in the same way as a missing path. Any other path always starts from the source document.

## Paths and values

Most library methods accept either a JSON Path or a value. These are equivalent:

```jolt
{
    "valueExists": "#exists($.some.json.path)",
    "otherValueExists": "#exists(#valueOf($.some.json.path))"
}
```
