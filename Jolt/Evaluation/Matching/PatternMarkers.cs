using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jolt.Evaluation.Matching
{
    /// <summary>
    /// The kinds of marker that an array or object pattern in #is can have in place of a value.
    /// </summary>
    internal enum PatternMarkerKind
    {
        /// <summary>
        /// A discard ("_"), which matches any one value.
        /// </summary>
        Discard,

        /// <summary>
        /// A variable that isn't declared yet, which matches any one value and is set to it (or, as a segment's element,
        /// to the run of values the segment matches).
        /// </summary>
        Capture,

        /// <summary>
        /// A segment of an array pattern (e.g. "2 in ..^3"), which matches a run of one or more elements.
        /// </summary>
        Segment,

        /// <summary>
        /// A regex literal, which matches one string value that the regular expression finds a match in.
        /// </summary>
        Regex
    }

    /// <summary>
    /// One end of an array pattern segment's range, as an index into the matched array: from its start, or from its end
    /// for one written with "^". An end that was left out has no index.
    /// </summary>
    internal readonly struct SegmentBound
    {
        public static readonly SegmentBound Omitted = new SegmentBound(null, false);

        public long? Index { get; }
        public bool IsFromEnd { get; }

        public SegmentBound(long? index, bool isFromEnd)
        {
            Index = index;
            IsFromEnd = isFromEnd;
        }

        /// <summary>
        /// Gets the index into an array of the given length, or null when the bound was left out.
        /// </summary>
        public long? ResolveFor(int length) => Index is long index ? (IsFromEnd ? length - index : index) : (long?)null;
    }

    /// <summary>
    /// A marker read from a pattern.
    /// </summary>
    internal sealed class PatternMarker
    {
        public PatternMarkerKind Kind { get; }
        public string? VariableName { get; }
        public IJsonToken? Element { get; }
        public SegmentBound Start { get; }
        public SegmentBound End { get; }
        public string? Pattern { get; }
        public RegexOptions Options { get; }

        public PatternMarker(PatternMarkerKind kind, string? variableName = default, IJsonToken? element = default, SegmentBound start = default, SegmentBound end = default, string? pattern = default, RegexOptions options = RegexOptions.None)
        {
            Kind = kind;
            VariableName = variableName;
            Element = element;
            Start = start;
            End = end;
            Pattern = pattern;
            Options = options;
        }
    }

    /// <summary>
    /// Creates and reads the markers that stand in for discards, captures, segments and regex literals in a pattern once it's evaluated
    /// into JSON. Each is an object with a reserved property, so that an object of the pattern's own (e.g. one with a
    /// "Kind" property) is never taken to be one.
    /// </summary>
    internal static class PatternMarkers
    {
        private const string KindProperty = "$joltPattern";
        private const string VariableProperty = "variable";
        private const string ElementProperty = "element";
        private const string StartProperty = "start";
        private const string StartFromEndProperty = "startFromEnd";
        private const string EndProperty = "end";
        private const string EndFromEndProperty = "endFromEnd";
        private const string PatternProperty = "pattern";
        private const string OptionsProperty = "options";

        public static IJsonToken? CreateDiscard(IJsonTokenReader reader)
        {
            return Create(reader, PatternMarkerKind.Discard, new Dictionary<string, object?>());
        }

        public static IJsonToken? CreateCapture(IJsonTokenReader reader, string variableName)
        {
            return Create(reader, PatternMarkerKind.Capture, new Dictionary<string, object?> { [VariableProperty] = variableName });
        }

        public static IJsonToken? CreateSegment(IJsonTokenReader reader, IJsonToken? element, SegmentBound start, SegmentBound end)
        {
            return Create(reader, PatternMarkerKind.Segment, new Dictionary<string, object?>
            {
                [ElementProperty] = element,
                [StartProperty] = start.Index,
                [StartFromEndProperty] = start.IsFromEnd,
                [EndProperty] = end.Index,
                [EndFromEndProperty] = end.IsFromEnd
            });
        }

        /// <summary>
        /// Creates the marker for a regex literal, which keeps its pattern and options rather than the regex itself, since
        /// a marker is JSON. The regex methods' static cache means that it isn't parsed again for each element it's tried on.
        /// </summary>
        public static IJsonToken? CreateRegex(IJsonTokenReader reader, Regex regex)
        {
            return Create(reader, PatternMarkerKind.Regex, new Dictionary<string, object?>
            {
                [PatternProperty] = regex.ToString(),
                [OptionsProperty] = (long)regex.Options
            });
        }

        /// <summary>
        /// Reads a marker from a token of a pattern, or gives null when the token is a value to match rather than a marker.
        /// </summary>
        public static PatternMarker? Read(IJsonToken? token)
        {
            if (!(token is IJsonObject obj) || !obj.HasProperty(KindProperty))
            {
                return null;
            }

            var kindName = obj[KindProperty]?.AsValue().ToTypeOf<string>();

            if (!Enum.TryParse<PatternMarkerKind>(kindName, out var kind))
            {
                return null;
            }

            return kind switch
            {
                PatternMarkerKind.Capture => new PatternMarker(kind, variableName: StringOf(obj, VariableProperty)),
                PatternMarkerKind.Segment => new PatternMarker(
                    kind,
                    element: obj[ElementProperty],
                    start: BoundOf(obj, StartProperty, StartFromEndProperty),
                    end: BoundOf(obj, EndProperty, EndFromEndProperty)),
                PatternMarkerKind.Regex => new PatternMarker(
                    kind,
                    pattern: StringOf(obj, PatternProperty),
                    options: (RegexOptions)(obj[OptionsProperty]?.AsValue().ToTypeOf<long>() ?? 0)),
                _ => new PatternMarker(kind)
            };
        }

        private static IJsonToken? Create(IJsonTokenReader reader, PatternMarkerKind kind, Dictionary<string, object?> properties)
        {
            var tokens = new Dictionary<string, IJsonToken?> { [KindProperty] = reader.CreateTokenFrom(kind.ToString()) };

            foreach (var property in properties)
            {
                tokens[property.Key] = property.Value is IJsonToken token ? token : reader.CreateTokenFrom(property.Value);
            }

            return reader.CreateTokenFrom(tokens);
        }

        private static string? StringOf(IJsonObject obj, string propertyName)
        {
            var token = obj[propertyName];

            return token is null || token.Type == JsonTokenType.Null ? null : token.AsValue().ToTypeOf<string>();
        }

        private static SegmentBound BoundOf(IJsonObject obj, string indexProperty, string fromEndProperty)
        {
            var index = obj[indexProperty];

            if (index is null || index.Type == JsonTokenType.Null || (index is IJsonValue value && value.ValueType == JsonValueType.Null))
            {
                return SegmentBound.Omitted;
            }

            return new SegmentBound(index.AsValue().ToTypeOf<long>(), obj[fromEndProperty]?.AsValue().ToTypeOf<bool>() == true);
        }
    }
}
