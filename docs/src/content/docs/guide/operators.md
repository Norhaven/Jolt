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
