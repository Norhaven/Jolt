using Jolt.Evaluation;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jolt.LanguageServer.Preview
{
    /// <summary>
    /// The value that a custom method returns in the preview, given by a preview input file's "mocks". A mock may
    /// return the same value for every call, or a value for particular arguments, checking its cases in order:
    /// <code>
    /// "lookupRegion": {
    ///   "cases": [
    ///     { "args": ["DE"], "returns": "EMEA" },
    ///     { "args": ["US"], "returns": "AMER" }
    ///   ],
    ///   "returns": "Unknown"
    /// }
    /// </code>
    /// The "returns" beside the cases is used when none of them match, and without it, such a call is an error.
    /// </summary>
    internal sealed class PreviewMock
    {
        public const string ReturnsProperty = "returns";
        public const string CasesProperty = "cases";
        public const string ArgumentsProperty = "args";

        private static readonly JsonSerializerOptions _argumentJson = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        private PreviewMock(string name, IReadOnlyList<MockCase> cases, string? returns)
        {
            Name = name;
            Cases = cases;
            Returns = returns;
        }

        public string Name { get; }

        /// <summary>
        /// Gets the values returned for particular arguments, in the order that they're checked.
        /// </summary>
        public IReadOnlyList<MockCase> Cases { get; }

        /// <summary>
        /// Gets the JSON returned when no case matches the arguments, or null when such a call is an error.
        /// </summary>
        public string? Returns { get; }

        /// <summary>
        /// Reads a mock from its property in an input file's "mocks", or gives why it can't be used.
        /// </summary>
        public static PreviewMock? Parse(string name, JsonElement element, out string? error)
        {
            error = null;

            var hasReturns = element.ValueKind == JsonValueKind.Object && element.TryGetProperty(ReturnsProperty, out _);
            var hasCases = element.ValueKind == JsonValueKind.Object && element.TryGetProperty(CasesProperty, out _);

            if (!hasReturns && !hasCases)
            {
                error = $"The mock for '{name}' must be an object with a \"returns\" property, e.g. {{ \"returns\": true }}, or a \"cases\" property with the values to return for particular arguments.";

                return null;
            }

            var cases = new List<MockCase>();

            if (hasCases)
            {
                var casesElement = element.GetProperty(CasesProperty);

                if (casesElement.ValueKind != JsonValueKind.Array)
                {
                    error = $"The \"cases\" of the mock for '{name}' must be an array, e.g. [{{ \"args\": [\"DE\"], \"returns\": \"EMEA\" }}].";

                    return null;
                }

                var index = 0;

                foreach (var caseElement in casesElement.EnumerateArray())
                {
                    index++;

                    if (caseElement.ValueKind != JsonValueKind.Object
                        || !caseElement.TryGetProperty(ArgumentsProperty, out var arguments)
                        || arguments.ValueKind != JsonValueKind.Array
                        || !caseElement.TryGetProperty(ReturnsProperty, out var caseReturns))
                    {
                        error = $"Case {index} of the mock for '{name}' must be an object with an \"args\" array and a \"returns\" property, e.g. {{ \"args\": [\"DE\"], \"returns\": \"EMEA\" }}.";

                        return null;
                    }

                    cases.Add(new MockCase(
                        arguments.EnumerateArray().Select(x => JsonNode.Parse(x.GetRawText())).ToArray(),
                        caseReturns.GetRawText()));
                }
            }

            var returns = hasReturns ? element.GetProperty(ReturnsProperty).GetRawText() : null;

            return new PreviewMock(name, cases, returns);
        }

        /// <summary>
        /// Gets the JSON that a call with the given arguments returns. Lambda arguments match any value in a case, as
        /// they're never called by a mock. A call that no case matches, when there's no "returns" for it, is an error.
        /// </summary>
        public string GetReturnsFor(IReadOnlyList<object?> arguments)
        {
            var values = arguments.Select(ToArgument).ToArray();
            var match = Cases.FirstOrDefault(x => x.Matches(values));

            if (match != null)
            {
                return match.Returns;
            }

            if (Returns != null)
            {
                return Returns;
            }

            var args = new JsonArray(values.Select(x => x.Value?.DeepClone()).ToArray()).ToJsonString(_argumentJson);
            var lambdaNote = values.Any(x => x.IsLambda) ? " Lambda arguments (shown as null) match any value." : string.Empty;

            throw new UnmatchedMockException(
                $"No case of the mock for '#{Name}' matches its arguments {args}, and it has no \"returns\" for other arguments. Add a case with \"args\": {args}, or a \"returns\" beside the \"cases\".{lambdaNote}");
        }

        /// <summary>
        /// Converts an argument that Jolt passed to a custom method into JSON, so that it can be compared with a case.
        /// </summary>
        private static MockArgument ToArgument(object? value) => value switch
        {
            LambdaMethod => new MockArgument(null, isLambda: true),
            _ => new MockArgument(ToJson(value), isLambda: false),
        };

        private static JsonNode? ToJson(object? value) => value switch
        {
            null => null,
            // A value's text is its content (e.g. a string without quotes), so its value is converted instead.
            IJsonValue jsonValue => ToJson(jsonValue.ToTypeOf<object>()),
            IJsonToken token => JsonNode.Parse(token.ToString() ?? "null"),
            string text => JsonValue.Create(text),
            bool flag => JsonValue.Create(flag),
            long number => JsonValue.Create(number),
            int number => JsonValue.Create(number),
            double number => JsonValue.Create(number),
            decimal number => JsonValue.Create(number),
            JsonNode node => node.DeepClone(),
            _ => JsonSerializer.SerializeToNode(value),
        };

        internal static bool JsonEquals(JsonNode? expected, JsonNode? actual)
        {
            if (expected is null || actual is null)
            {
                return expected is null && actual is null;
            }

            switch (expected)
            {
                case JsonObject expectedObject:
                    return actual is JsonObject actualObject
                        && expectedObject.Count == actualObject.Count
                        && expectedObject.All(x => actualObject.TryGetPropertyValue(x.Key, out var value) && JsonEquals(x.Value, value));

                case JsonArray expectedArray:
                    return actual is JsonArray actualArray
                        && expectedArray.Count == actualArray.Count
                        && expectedArray.Zip(actualArray).All(x => JsonEquals(x.First, x.Second));
            }

            var kind = expected.GetValueKind();

            if (kind != actual.GetValueKind())
            {
                return false;
            }

            return kind switch
            {
                // Numbers are compared by value, so that 1 matches 1.0 and 1e2 matches 100.
                JsonValueKind.Number => NumberEquals(expected.ToJsonString(), actual.ToJsonString()),
                JsonValueKind.String => expected.GetValue<string>() == actual.GetValue<string>(),
                _ => true,
            };
        }

        private static bool NumberEquals(string expected, string actual)
        {
            if (decimal.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out var expectedDecimal)
                && decimal.TryParse(actual, NumberStyles.Float, CultureInfo.InvariantCulture, out var actualDecimal))
            {
                return expectedDecimal == actualDecimal;
            }

            return double.Parse(expected, NumberStyles.Float, CultureInfo.InvariantCulture) == double.Parse(actual, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        internal sealed class MockCase
        {
            public MockCase(IReadOnlyList<JsonNode?> arguments, string returns)
            {
                Arguments = arguments;
                Returns = returns;
            }

            public IReadOnlyList<JsonNode?> Arguments { get; }

            public string Returns { get; }

            public bool Matches(IReadOnlyList<MockArgument> arguments) =>
                Arguments.Count == arguments.Count
                && Arguments.Zip(arguments).All(x => x.Second.IsLambda || JsonEquals(x.First, x.Second.Value));
        }

        internal readonly struct MockArgument
        {
            public MockArgument(JsonNode? value, bool isLambda)
            {
                Value = value;
                IsLambda = isLambda;
            }

            public JsonNode? Value { get; }

            public bool IsLambda { get; }
        }
    }

    internal sealed class UnmatchedMockException : Exception
    {
        public UnmatchedMockException(string message)
            : base(message)
        {
        }
    }
}
