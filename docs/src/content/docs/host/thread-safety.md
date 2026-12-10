---
title: Thread safety
description: Sharing one transformer between threads, and what has to stay with one transformation at a time.
sidebar:
  order: 8
---

A transformer can be created once and shared: kept in a field or registered as a singleton, and used from several threads or tasks at once. Each call to `Transform` (or one of the streaming methods) reads the transformer and the source document afresh and keeps what it's working on to itself, so calls running at the same time can't see or change each other's values.

```csharp
public sealed class OrderMapper
{
    // Created once, and used by every request.
    private static readonly IJsonTransformer<IJsonContext> Transformer =
        JoltJsonTransformer.DefaultWith<OrderMethods>(File.ReadAllText("order.jolt.json"));

    public string Map(string orderJson) => Transformer.Transform(orderJson);
}
```

Creating a transformer has a cost, mostly in finding the standard library's methods, so sharing one saves that on each call.

## What a shared transformer needs

A few things are shared by every transformation that a transformer runs, so they need some care:

- **Execution tracing** (`JoltOptions.WithExecutionTracing()`) keeps the traces of every transformation together in `ExecutionTraces`, so those of transformations running at the same time are interleaved there. Each entry, and the entries within it, belong to one transformation, and they build up with each one until they're taken with `TakeExecutionTraces()`, which gives each trace once even while transformations are running.
- **An evaluation observer** (`JoltOptions.WithEvaluationObserver()`) is called on the thread that runs each transformation, so it's called from several threads at once when the transformer is shared, and must be safe for that, such as by recording its observations in a `ConcurrentQueue`. Each transformation's observations are made on its own thread (or flow of execution), which is how they can be told apart.
- **The method context**, the object whose instance methods a transformer calls (e.g. `DefaultWith<TransformerMethods>(transformerJson, new TransformerMethods())`), is the same object for every transformation. Its methods must be safe to call from several threads at once if the transformer is shared, as static methods and delegates must be if they use shared state.
- **A context backs one transformer.** Creating a transformer sets up the context's methods, so a `JoltContext` shouldn't be used to create a second transformer while the first is in use. Each of the `DefaultWith` methods creates a context of its own, so this only matters for a context you create yourself.
- **Finish configuring before use.** The `JoltOptions` methods (such as `WithLooseErrorHandling()`) change the options they're called on, and the context's `Register...` and `Use...` methods change the context, so make those changes before creating the transformer rather than while it's being used.

Validating a transformer with `Validate()` doesn't change it, so it can run while the transformer is being used.
