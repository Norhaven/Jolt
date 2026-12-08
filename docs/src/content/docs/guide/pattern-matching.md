---
title: Pattern matching
description: Branching on the type and shape of data with #match, #is, #given and #default.
sidebar:
  order: 9
---

Most transformations need only what's covered so far and the library methods. When you need to decide what to output based on the **shape** of your data, use a [`#match`](../../reference/library/match/) expression.

A `#match` binds a value to a variable, then tries each case from top to bottom. Each case is an object with a single property: its name is the case's condition, made of `#is` and/or `#given`, and its value is the result. The value of the **first** case that matches becomes the result, or null if none of them do. A path that's missing from the source is matched as null, so it's matched by `#is(null)` if there's one, or else by `#default()`.

## Type patterns

[`#is`](../../reference/library/is/) with a type name checks the value's JSON type:

```jolt
{
    "#match($.somePath as @x) into 'result'": [
        { "#is(object)": "'Found an object'" },
        { "#is(array)": "'Found an array'" },
        { "#is(string)": "'Found a string'" },
        { "#is(integer)": "'Found an integer'" },
        { "#is(decimal)": "'Found a decimal'" },
        { "#is(boolean)": "'Found a boolean'" },
        { "#is(null)": "'Found a null value'" }
    ]
}
```

## Literal patterns

`#is` with a string, number or boolean literal matches a value equal to it, compared as it would be within an [array pattern](#array-patterns): text by its exact case, numbers by value (so `2` matches `2.0`), and never a value of another type (so `2` doesn't match `'2'`):

```jolt
{
    "#match($.status as @s) into 'label'": [
        { "#is('active')": "'Active'" },
        { "#is('pending')": "'Waiting'" },
        { "#is(0)": "'Not started'" },
        { "#is(true)": "'Done'" },
        { "#default()": "'Unknown'" }
    ]
}
```

## Regex patterns

`#is` with a [regex literal](../syntax/#regex-literals) matches a string that the regular expression finds a match in, with any of its flags:

```jolt
{
    "#match($.code as @c) into 'kind'": [
        { "#is(/^[A-Z]{3}-\\d{4}$/)": "'Product'" },
        { "#is(/^order-\\d+$/i)": "'Order'" },
        { "#default()": "'Unknown'" }
    ]
}
```

Only a string can match. A number, boolean, null, array or object never does, and isn't converted to text first, so `#is(/^\\d+$/)` doesn't match the number `1234`. To match a value as text, convert it before matching on it, such as with a variable:

```jolt
{
    "@code": "#toString($.code)",
    "#match(@code as @c) into 'kind'": [
        { "#is(/^\\d+$/)": "'Digits'" },
        { "#default()": "'Other'" }
    ]
}
```

A regex literal can also be part of an [array pattern](#array-patterns) or [object pattern](#object-patterns), where it matches one string in the same way: as an element, as a [segment's](#segment-ranges) element to match each element of a run, or as a property's value:

```jolt
{
    "#match($.order as @o) into 'kind'": [
        { "#is({ 'id': /^ORD-\\d+$/, 'tags': [/^[a-z]+$/ in ..] })": "'Tagged order'" },
        { "#default()": "'Other'" }
    ]
}
```

It's only part of the pattern where it's written in place of a value, so it's an error ([`JLT602`](../../reference/errors/jlt602/)) anywhere else, such as an argument of another method within the pattern (`#is([#length(@x[/a/])])`). Like `#isRegexMatch`, a match stops with [`JLT603`](../../reference/errors/jlt603/) if it takes longer than the [regex match timeout](../../host/options/#regex-match-timeout).

## Arbitrary conditions

For more flexibility, [`#given`](../../reference/library/given/) evaluates any boolean expression. It can replace `#is` or be combined with it. [`#default()`](../../reference/library/default/) always matches, so use it as the last case to catch everything else.

```jolt
{
    "#match($.somePath as @x) into 'result'": [
        { "#given(#isObject(@x) && #valueOf($.someOther) > 5)": "'Found a specific object'" },
        { "#default()": "'Found something else'" }
    ]
}
```

## Array patterns

For finer control over arrays, `#is` accepts an array pattern, which matches an array's elements in order. Each part of the pattern matches one element, apart from a segment, which matches a run of them, so the pattern has to account for every element.

```jolt
{
    "#match($.somePath as @x) into 'result'": [
        { "#is([])": "'Found an empty array'" },
        { "#is([_])": "'Found an array with exactly one element'" },
        { "#is([_, _])": "'Found an array with exactly two elements'" },
        { "#is(['test', _ in ..])": "'Found an array starting with test, followed by at least one more element'" },
        { "#is([_ in .., 'last'])": "'Found an array ending in last, after at least one other element'" },
        { "#is([_ in .., 3, _ in ..])": "'Found an array with a 3 that is neither first nor last'" }
    ]
}
```

- `_` is a **discard**: it matches any one element.
- Literal values such as `'test'` must match exactly, with text compared by its case. Numbers match by value, as with `==`, so `1` matches `1.0` but not `1.5`.
- An object or array as an element is a pattern of its own for that one element. `[{ 'a': _ }]` matches an array of exactly one object that has an `a` property, with any value and any other properties, and `[[1, _ in ..], _]` matches an array of two elements whose first is an array starting with 1.
- A **segment**, written as an element followed by `in` and a range, such as `_ in ..`, matches a run of **one or more** elements that each match its element. `2 in ..` matches a run of 2s, and `_ in ..` a run of anything.

### Segment ranges

A segment's range gives the bounds of its run as indexes into the array, as a [slice](../indexing-and-slicing/) does: the start is included and the end isn't, and `^` counts from the end. A start that's left out is where the previous part of the pattern ended, and an end that's left out is as far as the rest of the pattern allows.

| Pattern | Matches |
| ------- | ------- |
| `[_ in ..]` | Any array with at least one element |
| `[_, _ in ..]` | Any array with at least two elements |
| `[1, 2 in ..^3, _, 5, 6]` | `[1, 2, 2, 2, 2, 9, 5, 6]`: a 1, then 2s up to three elements from the end, then any element, then 5 and 6 |
| `[1, _ in .., 2 in 3..5, _ in ..]` | `[1, 9, 8, 2, 2, 2, 6, 7]`: a 1, then 2s at indexes 3 and 4, with anything before and after them |

A segment's start has to be where the parts of the pattern before it end, or the pattern doesn't match. When the rest of the pattern fixes where that is, validating the transformer reports bounds that can never line up ([`JLT594`](../../reference/errors/jlt594/)). For example, in `[_, 2 in 3..5, 7]`, the `_` always ends at index 1, so the 2s can't start at index 3. Adding `_ in ..` before them matches the elements in between.

When a segment's end is left out, it can end in several places, and each is tried in turn until the rest of the pattern matches. That's how `[_ in .., 3, _ in ..]` finds a 3 anywhere between the first and last elements.

A segment can only be used in an array pattern in `#is`, including an array nested within one ([`JLT595`](../../reference/errors/jlt595/)), and needs a range with `..` after its `in` ([`JLT596`](../../reference/errors/jlt596/)). A range after a variable's `in` anywhere else, such as `#foreach(@x in 1..3)`, is a parse error ([`JLT597`](../../reference/errors/jlt597/)).

A segment's element can be a nested pattern too, which each element of the run must match. `[{ 'a': _ } in ..]` matches a non-empty array of objects that all have an `a` property.

A variable within a segment's nested pattern, such as the `@name` of `[{ 'name': @name } in ..]`, would be captured again for each element of the run, keeping only the last element's value, so validation reports it ([`JLT598`](../../reference/errors/jlt598/)). Capture the run itself instead (`[@people in ..]`), match the element on its own (`[{ 'name': @name }, _ in ..]`), or give the segment a range of exactly one element, such as `{ 'name': @name } in 0..1`.

:::note
In earlier versions of Jolt, a discard at the end of an array pattern matched one or more elements, so `[_]` matched any array with elements, and an object or array within an array pattern was compared as a whole, so `[{ 'a': 1 }]` didn't match `[{ "a": 1, "b": 2 }]`. A discard now always matches one element, and a nested object or array is a pattern, so `[{ 'a': 1 }]` matches that array. Patterns that relied on the old meaning of a discard are written with a segment instead:

| Before | Now |
| ------ | --- |
| `[_]` (one or more) | `[_ in ..]` |
| `[_, _]` (at least two) | `[_, _ in ..]` |
| `['test', _]` (`test`, then at least one more) | `['test', _ in ..]` |
:::

## Object patterns

Object patterns work the same way and can mix in discards.

```jolt
{
    "#match($.somePath as @x) into 'result'": [
        { "#is({})": "'Found an object with zero or more properties'" },
        { "#is({ 'someName': 'someValue' })": "'Found an object where someName is someValue'" },
        { "#is({ 'someName': { 'nested': _ } })": "'Found an object where someName has a nested property'" },
        { "#is({ 'someName': [_, 'someValue', _ in ..] })": "'Found an object where someName is an array whose second element is someValue, followed by at least one more'" }
    ]
}
```

An object pattern requires the properties you list. The object may have any number of other properties. A property's value is compared as in an array pattern, so `{ 'count': 2 }` matches `{ "count": 2.0 }` but not `{ "count": 2.5 }`.

## Binding variables in patterns

An undeclared variable inside an array or object pattern is set to the value at that position. As a segment's element, such as `@rest in ..`, it's set to the run of elements that the segment matches, as a new array. Variables are set only when the whole pattern matches, and in the order they appear, so one set earlier in a case can be used later in the same case. Like lambda variables, they exist only within their case.

```jolt
{
    "#match($.somePath as @x) into 'result'": [
        { "#is({ 'name': @name, 'values': [@firstValue, _ in ..] })": "#append('Name is ', @name, ' and first value is ', @firstValue)" },
        { "#is([@head, @rest in ..])": "{ 'head': @head, 'rest': @rest }" },
        { "#is({ 'function': @f }) && #given(#isObject(@f))": "'Found a function object'" }
    ]
}
```

An undeclared variable can also be the whole pattern, such as `#is(@order)`, which matches any value, including null, and sets the variable to it. That gives a name to the value for a [`#given`](#arbitrary-conditions) later in the same case to test, or to use in a last case that catches everything else:

```jolt
{
    "#match($.order as @x) into 'size'": [
        { "#is(@order) && #given(@order.total > 100)": "'Large order {@order.id}'" },
        { "#is(string)": "'An order number'" },
        { "#is(@other)": "'Something else: {@other}'" }
    ]
}
```

A variable that's already declared, whether outside the `#match` or earlier in the case, isn't set again. It stands for its value instead, which is matched as that value would be if it were written in its place, as it is within an array or object pattern. For example, `#is(@limit)` matches a value equal to the number in `@limit`.

Only a variable on its own can be a pattern or part of one. A property or index of a variable, such as `#is(@x.total)`, `#is(@limits[0])` or `#is({ 'total': @x.total })`, is an error ([`JLT604`](../../reference/errors/jlt604/)). To test part of a value, capture it and test it with `#given`, as `#is(@order) && #given(@order.total > 100)` does above.

<!--
  TODO(docs): The README doesn't specify:
  - whether `#is(...) && #given(...)` means case keys are general boolean expressions over match predicates;
  Confirm against the parser and document here.
-->
