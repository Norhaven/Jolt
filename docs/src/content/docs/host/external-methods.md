---
title: External methods
description: Writing C# methods that transformers can call, including instance methods and lambda parameters.
sidebar:
  order: 1
---

External methods are methods you write in C# and register so transformers can call them. The easiest way is the `JoltExternalMethod` attribute from the `Jolt.Library` namespace.

## Static methods

```csharp
using Jolt.Library;

namespace JoltExample;

public class TransformerMethods
{
    [JoltExternalMethod]
    public static bool IsNotNull(string value) => value != null;
}
```

To give the method a different name inside transformers, pass an alias: `[JoltExternalMethod("differentName")]`.

The name that transformers call a method by, which is its alias or else its method name, can't be the name of a [standard library method](../../reference/library/), such as `count` or `first`, since a transformer could never call it. Creating a transformer with such a method raises [`JLT589`](../../reference/errors/jlt589/), unless the method is in a [namespace](#namespaces). Names are case-sensitive, so `First` is allowed.

Register the class when you create the transformer:

```csharp
using Jolt.Json.Newtonsoft;

public string TransformationExample(string transformerJson, string sourceJsonDocument)
{
    var transformer = JoltJsonTransformer.DefaultWith<TransformerMethods>(transformerJson);
    return transformer.Transform(sourceJsonDocument);
}
```

Then call it like any library method:

```jolt title="transformer.json"
{
    "result": "#IsNotNull(#valueOf($.stringValue))"
}
```

```json title="source.json"
{
    "stringValue": "not null"
}
```

```json title="output.json"
{
    "result": true
}
```

## Namespaces

A method can be scoped to a namespace with the attribute's `Namespace` property. A namespace is one or more names of letters and digits, separated by dots, such as `acme` or `acme.orders`:

```csharp
public class TransformerMethods
{
    [JoltExternalMethod(Namespace = "acme")]
    public static string Shout(string value) => value.ToUpperInvariant() + "!";

    [JoltExternalMethod("padStart", Namespace = "acme")]
    public static string PadWithDots(string value, long length) => value.PadLeft((int)length, '.');
}
```

A transformer can always call a method in a namespace by its qualified name, the namespace and the name separated by a dot:

```jolt
{
    "shouted": "#acme.Shout(#valueOf($.name))",
    "padded": "#valueOf($.code)->#acme.padStart(8)"
}
```

It can also call the method by its name alone, such as `#Shout(...)`, unless that name calls another method first. A name alone calls:

1. a standard library method with that name, then
2. a method outside of any namespace with that name, then
3. a method in a namespace with that name, as long as only one namespace has one.

So `#padStart(...)` still calls the standard library's [`#padStart`](../../reference/library/padstart/), and only `#acme.padStart(...)` calls the method above. That's why a method in a namespace may have a standard library method's name. If methods in two namespaces have the same name, calling it by that name alone raises [`JLT606`](../../reference/errors/jlt606/), and each call has to say which one it means with its qualified name. An invalid namespace raises [`JLT605`](../../reference/errors/jlt605/) when the transformer is created.

Namespaces keep a transformer working as Jolt grows. A method outside of any namespace stops working, with [`JLT589`](../../reference/errors/jlt589/), once a version of Jolt adds a standard library method with its name. A method in a namespace keeps working wherever it's called by its qualified name, so transformers that call it by its name alone only need those calls qualified. The VS Code extension offers that change as a quick fix, for one call or every call in a file.

## Return values

A method whose result is written directly to the output, as above, must return one of:

- a JSON-compatible value (string, boolean, number, …)
- an `IJsonToken`
- an `EvaluationResult`
- any other object, which is serialized to JSON

Custom types are serialized with **camelCase** property names, so output style stays consistent without per-context configuration.

## Instance methods

External methods can also be instance methods.

```csharp
[JoltExternalMethod]
public string ReverseString(string value) => new string(value.Reverse().ToArray());
```

Pass an instance when you create the transformer. It's used for every instance-method call during transformation.

```csharp
var transformer = JoltJsonTransformer.DefaultWith<TransformerMethods>(transformerJson, new TransformerMethods());
```

External methods support [piping](../../guide/methods-and-piping/#piping) like any other method:

```jolt
{
    "reversed": "#valueOf($.stringValue)->#ReverseString()"
}
```

With the same source document as before, the output is:

```json
{
    "reversed": "llun ton"
}
```

## Lambdas as parameters

External methods can accept a Jolt [lambda](../../guide/lambdas/). Declare the parameter as a `Func<>` whose type arguments are any types Jolt external methods support. Lambdas with one or two parameters and a return value are currently supported.

### One parameter

```csharp
[JoltExternalMethod("convertAllStringsToLongs")]
public static IEnumerable<long> ConvertAllStringsToLongs(IEnumerable<string> sequence, Func<string, long> convertStringToLong)
{
    foreach (var value in sequence)
    {
        yield return convertStringToLong(value);
    }
}
```

```jolt
{
    "converted": "#valueOf($.some.stringArray)->#convertAllStringsToLongs(@x: #toInteger(@x))"
}
```

### Two parameters with a custom type

```csharp
public sealed class ComplexObject
{
    public int Id { get; set; }
    public long Value { get; set; }
}

[JoltExternalMethod("accumulateWithCustomType")]
public static IEnumerable<ComplexObject> AccumulateWithCustomType(IEnumerable<long> sequence, Func<ComplexObject, long, long> accumulate)
{
    var complexObject = new ComplexObject { Id = 0, Value = 0 };

    foreach (var value in sequence)
    {
        complexObject.Id++;
        complexObject.Value = accumulate(complexObject, value);

        yield return complexObject;
    }
}
```

```jolt
{
    "accumulated": "#valueOf($.some.integerArray)->#accumulateWithCustomType(@x;@y: @x.value + @y)"
}
```

With `integerArray` set to `[1, 2, 3, 4]`, the result is:

```json
{
    "accumulated": [
        { "id": 1, "value": 1 },
        { "id": 2, "value": 3 },
        { "id": 3, "value": 6 },
        { "id": 4, "value": 10 }
    ]
}
```

Notice that inside the lambda, `@x.value` uses the camelCase name of the C# `Value` property.

:::tip
If you have a use case for lambdas with more than two parameters, [raise an issue](https://github.com/Norhaven/Jolt/issues/new/choose).
:::

## Registering without the attribute

See [manual registration](../manual-registration/) to register methods explicitly with `MethodRegistration`.
