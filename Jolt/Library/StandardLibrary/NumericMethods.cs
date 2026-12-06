using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Structure;
using System;

namespace Jolt.Library.StandardLibrary
{
    /// <summary>
    /// Methods that work on a single number, which pass through to .NET's <see cref="Math"/> methods. A whole number
    /// gives a whole number, and a value that isn't a number, including null, is an error (as with #roundTo).
    /// </summary>
    [IncludeInStandardLibrary]
    internal sealed class NumericMethods
    {
        [JoltLibraryMethod("abs")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Number)]
        public static IJsonToken? Absolute([JoltSupportedTypes(JoltTypes.Number)] object? value, EvaluationContext context)
        {
            return Apply("abs", value, x => Math.Abs(x), x => Math.Abs(x), context);
        }

        [JoltLibraryMethod("floor")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? Floor([JoltSupportedTypes(JoltTypes.Number)] object? value, EvaluationContext context)
        {
            return Apply("floor", value, x => x, x => ToWholeNumberIfPossible(Math.Floor(x)), context);
        }

        [JoltLibraryMethod("ceiling")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? Ceiling([JoltSupportedTypes(JoltTypes.Number)] object? value, EvaluationContext context)
        {
            return Apply("ceiling", value, x => x, x => ToWholeNumberIfPossible(Math.Ceiling(x)), context);
        }

        /// <summary>
        /// Applies an operation to a number, as a whole number when it is one and as a floating point number otherwise.
        /// </summary>
        private static IJsonToken? Apply(string methodName, object? value, Func<long, object> onInteger, Func<double, object> onFloatingPoint, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var token = context.CreateTokenFrom(resolved);

            if (!(token is IJsonValue number) || number.ValueType != JsonValueType.Number)
            {
                throw context.CreateExecutionErrorFor<NumericMethods>(ExceptionCode.UnableToPerformNumericLibraryCallOnNonNumericValue, methodName, DescribeType(token));
            }

            var result = number.ToTypeOf<object>() switch
            {
                long integer => onInteger(integer),
                int integer => onInteger(integer),
                var other => onFloatingPoint(Convert.ToDouble(other))
            };

            return context.CreateTokenFrom(result);
        }

        /// <summary>
        /// Gets a whole floating point number (e.g. the result of rounding down) as a whole number, so that it's written
        /// without a fractional part, unless it's too large to be one.
        /// </summary>
        private static object ToWholeNumberIfPossible(double value)
        {
            return value >= long.MinValue && value < long.MaxValue ? (object)(long)value : value;
        }

        private static string DescribeType(IJsonToken? token)
        {
            return token switch
            {
                IJsonValue value => value.ValueType.ToString().ToLowerInvariant(),
                null => "null",
                var other => other.Type.ToString().ToLowerInvariant()
            };
        }
    }
}
