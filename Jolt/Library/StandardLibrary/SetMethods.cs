using Jolt.Evaluation;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Jolt.Library.StandardLibrary
{
    /// <summary>
    /// Methods that combine two arrays as sets, comparing their elements by their JSON values (so objects and arrays are
    /// equal when their contents are, and numbers when their values are, as with ==). Each gives a new array, in the
    /// order the elements are first found, without duplicates, and leaves both arrays as they are.
    /// </summary>
    [IncludeInStandardLibrary]
    internal sealed class SetMethods
    {
        [JoltLibraryMethod("union")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Array)]
        public static IJsonToken? Union([JoltSupportedTypes(JoltTypes.Array)] object? value, [JoltSupportedTypes(JoltTypes.Array)] object? other, EvaluationContext context)
        {
            return Combine("union", value, other, context, (first, second, comparer) => first.Union(second, comparer));
        }

        [JoltLibraryMethod("intersect")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Array)]
        public static IJsonToken? Intersect([JoltSupportedTypes(JoltTypes.Array)] object? value, [JoltSupportedTypes(JoltTypes.Array)] object? other, EvaluationContext context)
        {
            return Combine("intersect", value, other, context, (first, second, comparer) => first.Intersect(second, comparer));
        }

        [JoltLibraryMethod("except")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Array)]
        public static IJsonToken? Except([JoltSupportedTypes(JoltTypes.Array)] object? value, [JoltSupportedTypes(JoltTypes.Array)] object? other, EvaluationContext context)
        {
            return Combine("except", value, other, context, (first, second, comparer) => first.Except(second, comparer));
        }

        /// <summary>
        /// Combines the elements of two arrays into a new array. The elements are only read, and the new array is made
        /// from copies of them, so neither array is changed. A missing array is taken to be an empty one.
        /// </summary>
        private static IJsonToken? Combine(
            string methodName,
            object? value,
            object? other,
            EvaluationContext context,
            Func<IEnumerable<IJsonToken>, IEnumerable<IJsonToken>, IEqualityComparer<IJsonToken>, IEnumerable<IJsonToken>> combine)
        {
            var first = ElementsOf(methodName, nameof(value), context.ResolveValueOf<IJsonArray>(value));
            var second = ElementsOf(methodName, nameof(other), context.ResolveValueOf<IJsonArray>(other));

            return context.CreateArrayFrom(combine(first, second, JsonContentComparer.Instance).ToArray());
        }

        private static IJsonToken[] ElementsOf(string methodName, string parameterName, object? resolved)
        {
            return resolved switch
            {
                null => Array.Empty<IJsonToken>(),
                IJsonArray array => array.ToArray(),
                var other => throw new ArgumentOutOfRangeException(parameterName, $"Unable to use method '{methodName}' with a value that isn't an array, found a value of type '{other.GetType()}'")
            };
        }
    }
}
