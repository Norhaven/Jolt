---
title: Operators
description: Arithmetic, comparison, string concatenation and logical operators.
sidebar:
  order: 3
---

## Math and equality

Jolt implements addition, subtraction, multiplication, division, and modulo (`+`, `-`, `*`, `/`, `%`), along with comparison and equality (`==`, `!=`, `>`, `>=`, `<`, `<=`). Operations can be parenthesized, and method results can be operands.

```json title="source.json"
{
    "first": 5,
    "second": 4,
    "third": 3,
    "fourth": 2,
    "fifth": 1
}
```

```jolt title="transformer.json"
{
    "result": "#valueOf($.first) * #valueOf($.second) - #valueOf($.third) + #valueOf($.fourth) / #valueOf($.fifth) == 19"
}
```

```json title="output.json"
{
    "result": true
}
```

## Comparing dates and times

`<`, `>`, `<=` and `>=` compare two strings that are ISO 8601 dates and times as the moments in time they represent, and `==` and `!=` treat two such strings as equal when they're the same moment, even if their text differs. A date and time without an offset (`Z` or e.g. `+02:00`) is taken to be in UTC, as the [date methods](../../reference/library/toepoch/) take it, and a date on its own is midnight on that day.

```json title="source.json"
{
    "created": "2024-01-15T10:30:00Z",
    "updated": "2024-01-15T12:30:00+02:00",
    "due": "2024-01-16",
    "orders": [
        { "id": 1, "placed": "2023-12-30T23:00:00-05:00" },
        { "id": 2, "placed": "2023-12-31T23:30:00-05:00" }
    ]
}
```

```jolt title="transformer.json"
{
    "isOverdue": "#valueOf($.created) > #valueOf($.due)",
    "sameMoment": "#valueOf($.created) == #valueOf($.updated)",
    "recentIds": "#select(#where($.orders, @o: @o.placed >= '2024-01-01'), @o: @o.id)"
}
```

```json title="output.json"
{
    "isOverdue": false,
    "sameMoment": true,
    "recentIds": [ 2 ]
}
```

Only strings in the ISO 8601 shape are dates and times here: a date (`yyyy-MM-dd`), optionally followed by `T` (or a space) and a time of at least hours and minutes. Any other strings, such as `3/4` or `10:30`, are compared for equality by their text alone, as before, and can't be ordered (see [JLT504](../../reference/errors/jlt504/)). Use [`#parseDateTime`](../../reference/library/parsedatetime/) to convert dates in other formats first.

:::note
`==` and `!=` compare the text of two strings first, so strings that are the same, or that aren't both dates and times, are never parsed.
:::

## Modulo

`%` gives the remainder after dividing its left operand by its right, as it does in C#. It has the same [precedence](../../reference/operator-precedence/) as `*` and `/`, and like them is evaluated from left to right, so `#valueOf($.a) % 4 * 2` is `(#valueOf($.a) % 4) * 2`, and `+`, `-` and comparisons apply after it. The remainder has the sign of the left operand (so `-7 % 3` is `-1`), and works with non-whole numbers too.

```json title="source.json"
{
    "count": 7,
    "price": 7.5,
    "items": [ 1, 2, 3, 4, 5, 6 ]
}
```

```jolt title="transformer.json"
{
    "isOdd": "#valueOf($.count) % 2 == 1",
    "remainder": "#valueOf($.count) % 3",
    "negative": "#valueOf($.count) * -1 % 3",
    "fraction": "#valueOf($.price) % 2",
    "evens": "#where($.items, @n: @n % 2 == 0)"
}
```

```json title="output.json"
{
    "isOdd": true,
    "remainder": 1,
    "negative": -1,
    "fraction": 1.5,
    "evens": [ 2, 4, 6 ]
}
```

:::caution
Dividing by zero, with `/` or `%`, raises [JLT587](../../reference/errors/jlt587/), so check for zero first when it can happen (e.g. `#if(#valueOf($.count) == 0, 0, #valueOf($.total) / #valueOf($.count))`), or catch it with [`#try`](../../reference/library/try/).
:::

## String concatenation

`+` is overloaded to concatenate strings, whether they come from the source document or are literals.

```json title="source.json"
{
    "value": "example"
}
```

```jolt title="transformer.json"
{
    "result": "#valueOf($.value) + #valueOf($.value) + 'hello'"
}
```

```json title="output.json"
{
    "result": "exampleexamplehello"
}
```

## Logical operators

`&&` and `||` take boolean operands and return a boolean.

- `||` returns `true` if at least one operand is `true`, short-circuiting at the first `true`.
- `&&` returns `true` only if both operands are `true`, short-circuiting at the first `false`.

```json title="source.json"
{
    "first": true,
    "second": false,
    "third": true
}
```

```jolt title="transformer.json"
{
    "orResult": "#valueOf($.first) || #valueOf($.second) || #valueOf($.third)",
    "andResult": "#valueOf($.first) && #valueOf($.second) && #valueOf($.third)",
    "combinedResult": "(#valueOf($.first) && #valueOf($.second)) || #valueOf($.third)"
}
```

```json title="output.json"
{
    "orResult": true,
    "andResult": false,
    "combinedResult": true
}
```

`&&` binds tighter than `||`, so `combinedResult` would be `true` even without the parentheses.

Because the right operand is skipped when the left one decides the result, the left operand can guard the right one. Here the comparison runs only when `$.discount` exists, so a missing value gives `false` instead of an error:

```jolt
{
    "hasDiscount": "#exists($.discount) && #valueOf($.discount) > 0"
}
```

### Logical NOT

`!` negates a boolean value.

```jolt
{
    "notFirst": "!#valueOf($.first)",
    "notSecond": "!#valueOf($.second)"
}
```

## Null-handling operators

`??` (null-coalescing), `?.` (null-safe dereferencing) and `?->` (null-conditional piping) are covered in [null handling](../null-handling/).

## Precedence

See the [operator precedence table](../../reference/operator-precedence/) for how mixed expressions are grouped.
