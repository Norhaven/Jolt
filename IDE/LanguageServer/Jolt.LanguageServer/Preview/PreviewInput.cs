using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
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
                using var document = JsonDocument.Parse(WithoutComments(text));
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

        /// <summary>
        /// Rewrites an input file without its comments (as a .input.jsonc file may have), so that the raw text of its
        /// source document and mocks can be read by any version of the Jolt library. Text without a '/' can't have a
        /// comment, so it's used as it is.
        /// </summary>
        /// <exception cref="JsonException">The text is not valid JSON.</exception>
        private static string WithoutComments(string text)
        {
            if (text.IndexOf('/') < 0)
            {
                return text;
            }

            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
            using var buffer = new MemoryStream();

            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                document.RootElement.WriteTo(writer);
            }

            return Encoding.UTF8.GetString(buffer.ToArray());
        }

        private static PreviewInput Invalid(string error) => new PreviewInput(null, new Dictionary<string, PreviewMock>(), error);
    }
}
