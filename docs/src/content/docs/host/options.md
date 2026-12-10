---
title: Options
description: Configuring error handling, logging, unsafe methods, regex match timeouts and execution tracing with JoltOptions.
sidebar:
  order: 7
---

`JoltOptions` controls how a transformer behaves when it runs: how errors are handled, whether it logs what it's doing, whether unsafe methods are allowed, how long a regular expression may take to match, and whether method calls are timed. Pass it as the last argument when you create the transformer:

```csharp
using Jolt;
using Jolt.Json.Newtonsoft;

var options = JoltOptions.Default
    .WithLooseErrorHandling()
    .WithLogging(loggerFactory);

var transformer = JoltJsonTransformer.DefaultWith<TransformerMethods>(transformerJson, new TransformerMethods(), options);
```

`JoltOptions.Default` gives a new instance each time it's read, with every option at its default. Each `With...` method changes that instance and returns it, so they can be chained. Without any options, a transformer uses the defaults.

| Method | Default | What it changes |
| ------ | ------- | --------------- |
| [`WithLooseErrorHandling()`](#error-handling) | Strict | An error leaves out the part of the output that it happened in, instead of failing the whole transformation. |
| [`WithLogging(ILoggerFactory)`](#logging) | No logging | Jolt logs its progress and its errors with your logger factory. |
| [`WithUnsafeAllowed()`](#unsafe-methods) | Not allowed | Unsafe methods, such as [`#eval`](../../reference/library/eval/), can be used. |
| [`WithRegexMatchTimeout(TimeSpan)`](#regex-match-timeout) | One second | How long a regular expression may take to match one value before it stops with an error. |
| [`WithExecutionTracing()`](#execution-tracing) | Off | Every method call is timed, for [execution tracing](../execution-tracing/). |
| [`WithEvaluationObserver(IEvaluationObserver)`](#evaluation-observers) | None | Each expression, and each part of one, is given to your observer with its value and time. |

The options can be read back from the `ErrorMode`, `LoggerFactory`, `IsLoggingEnabled`, `AllowUnsafeEvaluations`, `RegexMatchTimeout` and `IsExecutionTracingEnabled` properties.

## Error handling

By default, error handling is strict (`JoltErrorMode.Strict`): the first error stops the transformation, and `Transform` throws it.

Jolt's own errors are thrown as a `JoltException` (a `JoltParsingException`, `JoltExecutionException` or `JoltMethodResolutionException`), whose `Code` says what went wrong. Each code has a page in the [error code reference](../../reference/errors/). An error raised inside a method, including a library method, is thrown as [`JLT541`](../../reference/errors/jlt541/), which names the method as a transformer calls it, with the method's own error as its `InnerException`. That's so even for an error that comes from .NET rather than from Jolt, such as a `FormatException` when `#toInteger` is given text that isn't a number.

### Loose error handling

`WithLooseErrorHandling()` sets the error mode to `JoltErrorMode.Loose`, where an error only affects the part of the output that it happened in, and the rest of the transformer still runs:

- A property whose name or value fails is left out of the output.
- An array element that fails becomes `null`, so that the elements after it keep their positions.

For example, with this source document:

```json
{ "text": "abc", "num": 5 }
```

This transformer has an error in three places: `#toInteger` can't convert `"abc"`, a string can't be multiplied, and a number can't be looped over.

```jolt
{
    "count": "#valueOf($.num)",
    "parsed": "#valueOf($.text)->#toInteger()",
    "values": [ "#valueOf($.num)", "#valueOf($.text) * 2", 3 ],
    "#foreach(@x in $.num) into 'items'": [ "@x" ],
    "nested": { "fine": "#valueOf($.num)", "broken": "#nope()" }
}
```

With strict error handling it throws. With loose error handling, the output is:

```json
{ "count": 5, "values": [ 5, null, 3 ], "nested": { "fine": 5 } }
```

Errors are left out silently, so turn on [logging](#logging) as well to find out about them: each one is logged at the `Error` level. Loose error handling doesn't change what [`Validate()`](../validation/) reports.

:::caution[Variables]
When the expression that declares a variable fails, the variable isn't removed from the output (it's left as `"@name": null`), and the expressions that use it don't get a value. Use [`#try`](../../reference/library/try/) or `??` in the declaration instead, so that the variable always has a value.
:::

To recover from errors that you expect in particular places, rather than everywhere, use [`#try`](../../guide/error-handling/) within the transformer. It works in either error mode, and can check the error's code.

## Logging

`WithLogging` takes an `ILoggerFactory` from [Microsoft.Extensions.Logging](https://learn.microsoft.com/dotnet/core/extensions/logging), such as the one from your application's dependency injection container. Jolt creates its loggers from it, named after its classes (such as `Jolt.JoltTransformer` and `Jolt.Evaluation.ExpressionEvaluator`), so their levels can be set in your logging configuration.

```csharp
using var loggerFactory = LoggerFactory.Create(builder => builder
    .AddConsole()
    .AddFilter("Jolt", LogLevel.Warning));

var options = JoltOptions.Default.WithLogging(loggerFactory);
```

| Level | What's logged |
| ----- | ------------- |
| `Error` | Every error that Jolt creates, including those that a `#try` handles afterwards, and each error that loose error handling leaves out. |
| `Information`, `Debug` | Each expression as it's transformed, and each method as it's called. |

`Information` and `Debug` log several messages for each expression, so they're best kept for development. Messages can include values from the source document, such as a value that couldn't be converted.

## Unsafe methods

Some library methods are unsafe, because they can run expressions that aren't written in the transformer. Currently, the only one is [`#eval`](../../reference/library/eval/), which evaluates an expression held in a string, such as one from the source document. Calling an unsafe method fails with [`JLT560`](../../reference/errors/jlt560/) unless the transformer was created with `WithUnsafeAllowed()`.

Only allow unsafe methods when both the transformers and the documents they read are trusted.

`Validate()` reports every use of an unsafe method as an `UnsafeMethodUsage` issue, whether or not unsafe methods are allowed, so leave out issues of that type if your application allows them. In the VS Code extension, the `jolt.validation.allowUnsafeMethods` setting does the same.

## Regex match timeout

A regular expression with nested quantifiers, such as `^(a|aa)+$`, can backtrack through so many ways of matching some text that it takes minutes or longer to fail. So that one value can't hold up a transformation, [`#isRegexMatch`](../../reference/library/isregexmatch/) and [`#regexReplace`](../../reference/library/regexreplace/) stop with [`JLT603`](../../reference/errors/jlt603/) when a match takes longer than the regex match timeout. That's one second by default, which is far longer than a reasonable pattern takes on any likely value, and applies to [regex literals](../../guide/syntax/#regex-literals) and patterns given as strings alike.

`WithRegexMatchTimeout(TimeSpan)` sets another timeout, which is positive and less than 24 days, or `Regex.InfiniteMatchTimeout` for no time limit:

```csharp
var options = JoltOptions.Default.WithRegexMatchTimeout(TimeSpan.FromMilliseconds(200));
```

The timeout is for each match, so `#isRegexMatch` called for each element of an array can take up to the timeout for each one. A shorter timeout is worth setting when patterns or the text they're matched against come from people you don't trust, such as a pattern in the source document. The default is `JoltOptions.DefaultRegexMatchTimeout`.

## Execution tracing

`WithExecutionTracing()` times every method call and records checkpoints within it. After a run, the traces are in the `ExecutionTraces` property of the `IMessageProvider` exposed by the `JoltContext`, and `TakeExecutionTraces()` gives them and clears them. See [execution tracing](../execution-tracing/) for how to read them.

## Evaluation observers

`WithEvaluationObserver(IEvaluationObserver)` gives your observer each expression that a transformer evaluates, and each part of one: a method call (including each step of a pipe), variable, JSON Path, property dereference, index, operator, `!`, or array or object literal. It's meant for tools that show a transformer's intermediate values, such as the [VS Code extension's](../../getting-started/vscode-extension/) preview, and it makes transformations slower.

```csharp
public sealed class PrintingObserver : IEvaluationObserver
{
    public void OnEvaluated(EvaluationObservation observation)
    {
        var path = "$" + string.Concat(observation.PathSegments.Select(x => x is int i ? $"[{i}]" : $".{x}"));

        Console.WriteLine($"{path} {observation.Kind} {observation.Span}: {observation.Value ?? observation.ErrorCode} in {observation.SelfElapsed.TotalMilliseconds} ms");
    }
}

var transformer = JoltJsonTransformer.DefaultWith<object>(transformerJson, null, JoltOptions.Default.WithEvaluationObserver(new PrintingObserver()));
```

Each `EvaluationObservation` has:

| Property | What it is |
| -------- | ---------- |
| `TransformerName` | `Root` for the transformer being run, or the name that a `#transformWith()` call used. |
| `PathSegments` | Where the JSON string holding the expression is in the transformer, as property names (strings) and array indexes (integers). This is where it's written, even in a loop's template, which is copied for each item, or a property whose name was evaluated. |
| `IsPropertyName` | Whether the expression is the property's name rather than its value. |
| `Kind` | `Expression` for the whole JSON string, or the kind of part, such as `MethodCall` or `Operator`. |
| `Span` | Where the part is within the JSON string's text, or null for the whole string. |
| `Value` | What it evaluated to, as an `IJsonToken` or a plain value. For a path, it's the value at the path, from the root. |
| `Elapsed`, `SelfElapsed` | How long it took, with and without the parts of it that were observed separately. |
| `Error`, `ErrorCode` | The exception that it failed with, and its Jolt code (e.g. `JLT587`), or null. |

The observer is called on the thread that runs the transformation, so when the transformer is shared between threads, the observer must be safe to call from several of them at once (see [thread safety](../thread-safety/)). It's called as each part finishes, so a method call's arguments come before the call. An expression that's evaluated more than once, such as in a loop's template or a lambda, is observed each time. The parts of text that `#eval()` evaluates aren't observed, since that text isn't in the transformer, though the `#eval()` call is.
