using Jolt.Evaluation;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal static class TypeAndConversionMethods
    {
        [JoltLibraryMethod("merge")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Object)]
        public static IJsonToken? Merge([JoltSupportedTypes(JoltTypes.Object)] object? first, [JoltSupportedTypes(JoltTypes.Object)] object? second, EvaluationContext context)
        {
            // A side of the merge reached through a null-safe dereference is treated as an empty object,
            // so the other side is returned as-is.

            var firstResolved = context.ResolveValueOf<IJsonObject>(first);
            var secondResolved = context.ResolveValueOf<IJsonObject>(second);

            return (firstResolved, secondResolved) switch
            {
                (null, null) => context.CreateNullToken(),
                (IJsonObject firstToken, null) => firstToken,
                (null, IJsonObject secondToken) => secondToken,
                (IJsonObject firstToken, IJsonObject secondToken) => firstToken.MergeWith(secondToken),
                _ => throw new ArgumentOutOfRangeException(nameof(first), $"Unable to merge non-object types. Received types '{first?.GetType()}' and '{second?.GetType()}'")
            };
        }

        [JoltLibraryMethod("isMissing")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsMissing([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? pathOrValue, EvaluationContext context)
        {
            var valueExists = pathOrValue != null;

            if (pathOrValue is DereferencedPath dereferenced)
            {
                // A chain skipped by a null-safe dereference gives null, rather than finding a missing property.

                return context.CreateTokenFrom(dereferenced.MissingPaths.Length > 0 && !dereferenced.IsNullSafe);
            }

            if (pathOrValue is QueryPathReference path)
            {
                var tokenValue = context.SelectTokenAt(path);
                var tokenMissing = context.IsMissingFrom(path, tokenValue);

                return context.CreateTokenFrom(tokenMissing);
            }

            return context.CreateTokenFrom(!valueExists);
        }

        [JoltLibraryMethod("isNull")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsNull([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? pathOrValue, EvaluationContext context)
        {
            // A missing path or property isn't null, since there's no value at all, but a chain skipped by a null-safe dereference gives null.

            var isNull = pathOrValue switch
            {
                null => true,
                DereferencedPath dereferenced => dereferenced.IsNullSafe || (dereferenced.MissingPaths.Length == 0 && ValueResolutionExtensions.IsNull(dereferenced.ObtainableToken)),
                QueryPathReference path => context.SelectTokenAt(path) is IJsonToken token && ValueResolutionExtensions.IsNull(token),
                RangeVariable variable => ValueResolutionExtensions.IsNull(variable.Value),
                IJsonToken token => ValueResolutionExtensions.IsNull(token),
                _ => false
            };

            return context.CreateTokenFrom(isNull);
        }

        [JoltLibraryMethod("exists")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? Exists([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? pathOrValue, EvaluationContext context)
        {
            var valueExists = pathOrValue != null;

            if (pathOrValue is DereferencedPath dereferenced)
            {
                if (dereferenced.MissingPaths.Length > 0)
                {
                    return context.CreateTokenFrom(false);
                }

                pathOrValue = dereferenced.ObtainableToken;
            }

            if (pathOrValue is RangeVariable variable)
            {
                var variableValue = variable.Value;
                var tokenExists = variableValue != null && variableValue.Type != JsonTokenType.Null && variableValue.ToTypeOf<object>() != null;

                return context.CreateTokenFrom(tokenExists);
            }

            if (pathOrValue is IJsonToken token)
            {
                var tokenExists = valueExists && token.Type != JsonTokenType.Null && token.AsValue().ToTypeOf<object>() != null;

                return context.CreateTokenFrom(tokenExists);
            }

            if (pathOrValue is QueryPathReference path)
            {
                var tokenValue = context.SelectTokenAt(path);

                var tokenExists = !context.IsMissingFrom(path, tokenValue) && tokenValue.Type != JsonTokenType.Null;

                return context.CreateTokenFrom(tokenExists);
            }

            return context.CreateTokenFrom(valueExists);
        }

        [JoltLibraryMethod("roundTo")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Number)]
        public static IJsonToken? RoundTo([JoltSupportedTypes(JoltTypes.Number)] object? value, [JoltSupportedTypes(JoltTypes.Integer)] object? decimalPlaces, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var resolvedValue = context.CreateTokenFrom(resolved);
            var places = context.ResolveArgumentOf<object>(decimalPlaces);

            object? rounded = resolvedValue switch
            {
                IJsonValue token when token.ValueType == JsonValueType.Number && places is long i => Math.Round(token.ToTypeOf<double>(), (int)i),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to determine rounding for unsupported object types '{value?.GetType()}' and '{decimalPlaces?.GetType()}'")
            };

            return context.CreateTokenFrom(rounded);
        }

        [JoltLibraryMethod("isInteger")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsInteger([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = ResolveForTypeCheck(value, context);

            return context.CreateTokenFrom(resolved is int || resolved is long || ((resolved is double || resolved is decimal) && !resolved.ToString().Contains(".")));
        }

        [JoltLibraryMethod("isString")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsString([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = ResolveForTypeCheck(value, context);

            return context.CreateTokenFrom(resolved is string);
        }

        [JoltLibraryMethod("isDecimal")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsDecimal([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = ResolveForTypeCheck(value, context);

            return context.CreateTokenFrom(resolved is decimal || resolved is double);
        }

        [JoltLibraryMethod("isBoolean")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsBoolean([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = ResolveForTypeCheck(value, context);

            return context.CreateTokenFrom(resolved is bool);
        }

        [JoltLibraryMethod("isArray")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsArray([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = ResolveForTypeCheck(value, context);

            return context.CreateTokenFrom(resolved is IJsonArray || resolved?.GetType().IsArray == true);
        }

        [JoltLibraryMethod("isObject")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsObject([JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = ResolveForTypeCheck(value, context);

            return context.CreateTokenFrom(resolved is IJsonObject);
        }

        private static object? ResolveForTypeCheck(object? value, EvaluationContext context)
        {
            // A path resolves to a JSON token rather than the value it holds, while a range variable or literal
            // is already a value, so unwrap JSON values to check every source the same way. Arrays and objects
            // are kept as tokens since that's what they're checked against.

            var resolved = context.ResolveValueOrNullOf<object>(value);

            return resolved is IJsonValue token ? token.ToTypeOf<object>() : resolved;
        }

        [JoltLibraryMethod("isEmpty")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsEmpty([JoltSupportedTypes(JoltTypes.String | JoltTypes.Array)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateTokenFrom(false);
            }

            var empty = resolved switch
            {
                IJsonArray array => array.Length == 0,
                IJsonValue val when val.IsString() => val.ToTypeOf<string>().Length == 0,
                string val => val.Length == 0 || (val.Length == 2 && val.Replace("'", string.Empty).Length == 0), // The presence of a string literal should register as empty.
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to check emptiness with unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(empty);
        }

        [JoltLibraryMethod("toInteger")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? ToInteger([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number | JoltTypes.Boolean)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            return ConvertToType<long>(resolved, context);
        }

        [JoltLibraryMethod("toString")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? ToString([JoltSupportedTypes(JoltTypes.Any)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            var convertedValue = resolved?.ToString();

            return context.CreateTokenFrom(convertedValue);
        }

        [JoltLibraryMethod("toDecimal")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Decimal)]
        public static IJsonToken? ToDecimal([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number | JoltTypes.Boolean)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            return ConvertToType<double>(resolved, context);
        }

        [JoltLibraryMethod("toBoolean")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? ToBool([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number | JoltTypes.Boolean)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            return ConvertToType<bool>(resolved, context);
        }

        private static IJsonToken? ConvertToType<T>(object? value, EvaluationContext context)
        {
            if (value is IJsonToken token)
            {
                value = token.AsValue().ToTypeOf<object>();
            }
            else if (value is RangeVariable val)
            {
                value = val.Value.Type switch
                {
                    JsonTokenType.Value when val.Value.AsValue().ValueType == JsonValueType.String => val.Value.AsValue().ToTypeOf<string>(),
                    JsonTokenType.Value when val.Value.AsValue().ValueType == JsonValueType.Number => val.Value.AsValue().ToTypeOf<double>(),
                    JsonTokenType.Value when val.Value.AsValue().ValueType == JsonValueType.Boolean => val.Value.AsValue().ToTypeOf<bool>(),
                    _ => val.Value
                };
            }

            if (value is null || value is T)
            {
                return context.CreateTokenFrom(value);
            }
            else if (value is string text)
            {
                if (typeof(T) == typeof(long) && long.TryParse(text, out var longResult))
                {
                    return context.CreateTokenFrom(longResult);
                }
                else if (typeof(T) == typeof(double) && double.TryParse(text, out var doubleResult))
                {
                    return context.CreateTokenFrom(doubleResult);
                }
                else if (typeof(T) == typeof(bool) && bool.TryParse(text, out var boolResult))
                {
                    return context.CreateTokenFrom(boolResult);
                }
            }

            var convertedValue = Convert.ChangeType(value, typeof(T));

            return context.CreateTokenFrom(convertedValue);
        }
    }
}
