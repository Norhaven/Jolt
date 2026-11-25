using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Jolt.LanguageServer.Preview
{
    /// <summary>
    /// A preview input file (e.g. .jolt/orders/multi-item-order.input.json), which holds the source document to run a
    /// transformer against, along with the values that the transformer's custom methods return while previewing it:
    /// <code>
    /// {
    ///   "input": { ... },
    ///   "mocks": { "lookupRegion": { "returns": "EMEA" } }
    /// }
    /// </code>
    /// A mock may also return a value for particular arguments (see <see cref="PreviewMock"/>).
    /// </summary>
    internal sealed class PreviewInput
    {
        public const string InputProperty = "input";
        public const string MocksProperty = "mocks";

        private PreviewInput(string? source, IReadOnlyDictionary<string, PreviewMock> mocks, string? error)
        {
            Source = source;
            Mocks = mocks;
            Error = error;
        }

        /// <summary>
        /// Gets the source document's JSON, or null when the file is invalid.
        /// </summary>
        public string? Source { get; }

        /// <summary>
        /// Gets the mock for each mocked method, by method name.
        /// </summary>
        public IReadOnlyDictionary<string, PreviewMock> Mocks { get; }

        /// <summary>
        /// Gets why the file can't be used, or null when it can.
        /// </summary>
        public string? Error { get; }

        public static PreviewInput Parse(string text)
        {
            // Input files may hold large documents, so they're read with System.Text.Json rather than the server's own
            // JSON parser, which records the offset of every character in every string.
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object)
                {
                    return Invalid("The input file must be an object with an \"input\" property.");
                }

                if (!root.TryGetProperty(InputProperty, out var input))
                {
                    return Invalid("The input file has no \"input\" property with the source document to transform.");
                }

                var mocks = new Dictionary<string, PreviewMock>(StringComparer.Ordinal);

                if (root.TryGetProperty(MocksProperty, out var mocksElement))
                {
                    if (mocksElement.ValueKind != JsonValueKind.Object)
                    {
                        return Invalid("The input file's \"mocks\" property must be an object, with a property for each method.");
                    }

                    foreach (var mock in mocksElement.EnumerateObject())
                    {
                        var name = mock.Name.TrimStart('#');
                        var parsed = PreviewMock.Parse(name, mock.Value, out var error);

                        if (parsed is null)
                        {
                            return Invalid(error!);
                        }

                        mocks[name] = parsed;
                    }
                }

                return new PreviewInput(input.GetRawText(), mocks, null);
            }
            catch (JsonException ex)
            {
                var location = ex.LineNumber is long line ? $" (line {line + 1}, position {(ex.BytePositionInLine ?? 0) + 1})" : string.Empty;

                return Invalid($"The input file isn't valid JSON{location}.");
            }
        }

        private static PreviewInput Invalid(string error) => new PreviewInput(null, new Dictionary<string, PreviewMock>(), error);
    }
}
