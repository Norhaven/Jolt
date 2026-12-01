using Jolt.Evaluation;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Jolt.Library
{
    /// <summary>
    /// Compares JSON tokens by their contents, at every level: numbers by value, as with == (so 1 and 1.0 are equal,
    /// including within objects and arrays), strings with their case, other values by value and type, objects when
    /// they have the same property names with equal values in any order, and arrays when they have equal elements in
    /// the same order. The JSON libraries' own comparisons aren't used, since they compare numbers by how they're
    /// held (and Newtonsoft's hash codes come from the instance rather than its contents), so the hash codes here
    /// follow the same rules: a number by its value as a double, an object regardless of the order of its properties.
    /// </summary>
    internal sealed class JsonContentComparer : IEqualityComparer<IJsonToken>
    {
        public static readonly JsonContentComparer Instance = new JsonContentComparer();

        public bool Equals(IJsonToken? x, IJsonToken? y)
        {
            if (IsNull(x) || IsNull(y))
            {
                return IsNull(x) && IsNull(y);
            }

            switch (x)
            {
                case IJsonObject leftObject:
                    return y is IJsonObject rightObject && ObjectsAreEqual(leftObject, rightObject);

                case IJsonArray leftArray:
                    return y is IJsonArray rightArray && leftArray.Count() == rightArray.Count() && leftArray.Zip(rightArray, (a, b) => Equals(a, b)).All(isEqual => isEqual);

                default:
                    return !(y is IJsonObject) && !(y is IJsonArray) && ValuesAreEqual(x!.AsValue(), y!.AsValue());
            }
        }

        public int GetHashCode(IJsonToken? token)
        {
            if (IsNull(token))
            {
                return 0;
            }

            unchecked
            {
                switch (token)
                {
                    case IJsonObject obj:
                        // Each property adds to the hash code on its own, so that their order doesn't change it.

                        return obj.Aggregate(17, (hash, property) => hash + (StringComparer.Ordinal.GetHashCode(property.PropertyName) * 31 ^ GetHashCode(property.Value)));

                    case IJsonArray array:
                        return array.Aggregate(19, (hash, element) => hash * 31 + GetHashCode(element));

                    default:
                        return HashOfValue(token!.AsValue());
                }
            }
        }

        private bool ObjectsAreEqual(IJsonObject left, IJsonObject right)
        {
            var rightProperties = new Dictionary<string, IJsonToken?>(StringComparer.Ordinal);

            foreach (var property in right)
            {
                rightProperties[property.PropertyName] = property.Value;
            }

            var leftCount = 0;

            foreach (var property in left)
            {
                leftCount++;

                if (!rightProperties.TryGetValue(property.PropertyName, out var rightValue) || !Equals(property.Value, rightValue))
                {
                    return false;
                }
            }

            return leftCount == rightProperties.Count;
        }

        private static bool ValuesAreEqual(IJsonValue left, IJsonValue right)
        {
            if (left.ValueType != right.ValueType)
            {
                return false;
            }

            var leftValue = left.ToTypeOf<object>();
            var rightValue = right.ToTypeOf<object>();

            // Numbers are equal by value, as they are with ==, so 1 and 1.0 are the same.

            if (left.ValueType == JsonValueType.Number && Numeric.IsSupported(leftValue) && Numeric.IsSupported(rightValue))
            {
                return new Numeric(leftValue).Equals(new Numeric(rightValue));
            }

            return object.Equals(leftValue, rightValue);
        }

        private static int HashOfValue(IJsonValue token)
        {
            var value = token.ToTypeOf<object>();

            return value switch
            {
                null => 0,
                long number => ((double)number).GetHashCode(),
                int number => ((double)number).GetHashCode(),
                decimal number => ((double)number).GetHashCode(),
                double number => number.GetHashCode(),
                float number => ((double)number).GetHashCode(),
                string text => StringComparer.Ordinal.GetHashCode(text),
                var other => other.GetHashCode()
            };
        }

        private static bool IsNull(IJsonToken? token)
        {
            return token is null || token.Type == JsonTokenType.Null || (token is IJsonValue value && value.ValueType == JsonValueType.Null);
        }
    }
}
