using Jolt.Evaluation;
using Jolt.LanguageServer.Mapping;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jolt.LanguageServer.Preview
{
    /// <summary>
    /// Collects what each expression in a preview's run evaluated to and how long it took, combining the evaluations of
    /// an expression that runs more than once (e.g. in a loop's template), and then places them in the documents.
    /// </summary>
    internal sealed class EvaluationRecorder : IEvaluationObserver
    {
        /// <summary>
        /// The most expressions that are kept, so that a large transformer's results stay a reasonable size.
        /// </summary>
        public const int MaxLocations = 5000;

        /// <summary>
        /// The most distinct values that are kept for each expression.
        /// </summary>
        public const int MaxValues = 3;

        /// <summary>
        /// The longest a value's text is kept, after which it's cut short with an ellipsis.
        /// </summary>
        public const int MaxValueLength = 200;

        private static readonly JsonSerializerOptions _valueJson = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private readonly Dictionary<Key, Entry> _entries = new Dictionary<Key, Entry>();

        public bool IsTruncated { get; private set; }

        public void OnEvaluated(EvaluationObservation observation)
        {
            var key = new Key(observation.TransformerName, JsonPathIndex.GetPath(observation.PathSegments), observation.IsPropertyName, observation.Span?.Start ?? -1, observation.Span?.Length ?? -1, observation.Kind);

            if (!_entries.TryGetValue(key, out var entry))
            {
                if (_entries.Count >= MaxLocations)
                {
                    IsTruncated = true;
                    return;
                }

                entry = new Entry(key, _entries.Count);
                _entries[key] = entry;
            }

            entry.Count++;
            entry.Total += observation.Elapsed;
            entry.Self += observation.SelfElapsed;
            entry.Max = observation.Elapsed > entry.Max ? observation.Elapsed : entry.Max;

            if (observation.Error != null)
            {
                entry.ErrorCount++;

                // The first error is the one that's described, along with the errors within it.
                if (entry.ErrorMessage is null)
                {
                    var errors = TransformError.Describe(observation.Error);

                    entry.ErrorCode = observation.ErrorCode;
                    entry.ErrorMessage = observation.Error.Message;
                    entry.InnerErrors = errors.Count > 1 ? errors.Skip(1).ToList() : null;
                }
            }
            else if (entry.Values.Count < MaxValues)
            {
                // Values are only turned into text while more are wanted, since a loop's can be many and large.
                var text = Format(observation.Value);

                if (!entry.Values.Contains(text))
                {
                    entry.Values.Add(text);
                }
            }
        }

        /// <summary>
        /// Places the evaluations in the documents of the transformers they were in, the one being previewed ("Root") and
        /// those that #transformWith called by name, in document order. Those that can't be placed are left out.
        /// </summary>
        public (List<EvaluationSummary> Evaluations, bool IsTruncated) GetEvaluations(IReadOnlyDictionary<string, (string Uri, string Text)> documents)
        {
            var summaries = new List<(string Uri, int Start, int Order, EvaluationSummary Summary)>();
            var located = new Dictionary<string, (string Uri, JsonPathIndex Index, TextLines Lines)?>();

            foreach (var entry in _entries.Values)
            {
                if (!located.TryGetValue(entry.Key.TransformerName, out var document))
                {
                    document = Locate(documents, entry.Key.TransformerName);
                    located[entry.Key.TransformerName] = document;
                }

                if (!(document is var (uri, index, lines)))
                {
                    continue;
                }

                var pathEntry = index.Find(entry.Key.Path);
                var str = entry.Key.IsPropertyName ? pathEntry?.Key : pathEntry?.Value as JsonStringSyntax;

                if (str is null)
                {
                    continue;
                }

                int start, end;

                if (entry.Key.SpanStart < 0)
                {
                    // The whole expression, without its quotes.
                    (start, end) = (str.Start + 1, str.End - 1);
                }
                else if (entry.Key.SpanStart + entry.Key.SpanLength <= str.Value.Length)
                {
                    (start, end) = (str.RawOffsets[entry.Key.SpanStart], str.RawOffsets[entry.Key.SpanStart + entry.Key.SpanLength]);
                }
                else
                {
                    continue;
                }

                summaries.Add((uri, start, entry.Order, new EvaluationSummary
                {
                    Uri = uri,
                    Range = lines.GetRange(start, end),
                    Kind = ToKindName(entry.Key.Kind),
                    IsPropertyName = entry.Key.IsPropertyName,
                    Count = entry.Count,
                    TotalMilliseconds = entry.Total.TotalMilliseconds,
                    SelfMilliseconds = entry.Self.TotalMilliseconds,
                    MaxMilliseconds = entry.Max.TotalMilliseconds,
                    Values = entry.Values,
                    ErrorCount = entry.ErrorCount > 0 ? entry.ErrorCount : (int?)null,
                    ErrorCode = entry.ErrorCode,
                    ErrorMessage = entry.ErrorMessage,
                    InnerErrors = entry.InnerErrors,
                }));
            }

            // Wider ranges first where they start together, so that a whole expression comes before its first part.
            var ordered = summaries
                .OrderBy(x => x.Uri, StringComparer.Ordinal)
                .ThenBy(x => x.Start)
                .ThenByDescending(x => ToOffset(x.Summary.Range.End))
                .ThenBy(x => x.Summary.Kind == "expression" ? 0 : 1)
                .ThenBy(x => x.Order)
                .Select(x => x.Summary)
                .ToList();

            return (ordered, IsTruncated);
        }

        private static long ToOffset(Protocol.Position position) => ((long)position.Line << 32) | (uint)position.Character;

        private static (string Uri, JsonPathIndex Index, TextLines Lines)? Locate(IReadOnlyDictionary<string, (string Uri, string Text)> documents, string transformerName)
        {
            if (!documents.TryGetValue(transformerName, out var document))
            {
                return null;
            }

            try
            {
                // Comments (in .jolt.jsonc files) keep their place in the text, so offsets in the document are unchanged.
                var text = JsonComments.Blank(document.Text);

                return (document.Uri, new JsonPathIndex(JsonSyntaxParser.Parse(text)), new TextLines(text));
            }
            catch (JsonSyntaxException)
            {
                return null;
            }
        }

        /// <summary>
        /// Gets the text of a value as JSON, on one line (e.g. "[1,2]" or "\"text\""), cut short when it's long.
        /// </summary>
        internal static string Format(object? value)
        {
            string text;

            try
            {
                text = value switch
                {
                    null => "null",
                    IJsonValue jsonValue => JsonSerializer.Serialize(jsonValue.ToTypeOf<object>(), _valueJson),
                    IJsonToken token => JsonNode.Parse(token.ToString() ?? "null")?.ToJsonString(_valueJson) ?? "null",
                    _ => JsonSerializer.Serialize(value, _valueJson)
                };
            }
            catch (Exception)
            {
                text = value?.ToString() ?? "null";
            }

            return text.Length > MaxValueLength ? text.Substring(0, MaxValueLength - 1) + "…" : text;
        }

        private static string ToKindName(EvaluationObservationKind kind)
        {
            var name = kind.ToString();

            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        private readonly struct Key : IEquatable<Key>
        {
            public Key(string transformerName, string path, bool isPropertyName, int spanStart, int spanLength, EvaluationObservationKind kind)
            {
                TransformerName = transformerName;
                Path = path;
                IsPropertyName = isPropertyName;
                SpanStart = spanStart;
                SpanLength = spanLength;
                Kind = kind;
            }

            public string TransformerName { get; }

            public string Path { get; }

            public bool IsPropertyName { get; }

            public int SpanStart { get; }

            public int SpanLength { get; }

            public EvaluationObservationKind Kind { get; }

            public bool Equals(Key other) =>
                TransformerName == other.TransformerName && Path == other.Path && IsPropertyName == other.IsPropertyName
                && SpanStart == other.SpanStart && SpanLength == other.SpanLength && Kind == other.Kind;

            public override bool Equals(object? obj) => obj is Key other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(TransformerName, Path, IsPropertyName, SpanStart, SpanLength, Kind);
        }

        private sealed class Entry
        {
            public Entry(Key key, int order)
            {
                Key = key;
                Order = order;
            }

            public Key Key { get; }

            /// <summary>
            /// Gets when the expression was first evaluated, which orders those at the same place.
            /// </summary>
            public int Order { get; }

            public int Count { get; set; }

            public TimeSpan Total { get; set; }

            public TimeSpan Self { get; set; }

            public TimeSpan Max { get; set; }

            public List<string> Values { get; } = new List<string>();

            public int ErrorCount { get; set; }

            public string? ErrorCode { get; set; }

            public string? ErrorMessage { get; set; }

            public List<TransformError>? InnerErrors { get; set; }
        }
    }
}
