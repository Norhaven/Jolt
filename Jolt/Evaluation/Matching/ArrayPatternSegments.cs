using Jolt.Expressions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jolt.Evaluation.Matching
{
    /// <summary>
    /// Finds and checks array pattern segments (e.g. "2 in ..^3") in a pattern of #is, and describes them as they're
    /// written for the messages of errors about them.
    /// </summary>
    internal static class ArrayPatternSegments
    {
        /// <summary>
        /// Gets the arrays within a pattern of #is that are matched as array patterns: the pattern itself, when it's an
        /// array, and those within it at any depth, as property values of an object pattern, elements of an array pattern,
        /// or the elements of segments.
        /// </summary>
        public static IEnumerable<ArrayLiteralExpression> FindArrayPatterns(Expression pattern)
        {
            switch (pattern)
            {
                case ArrayLiteralExpression array:
                    yield return array;

                    foreach (var element in array.Elements)
                        foreach (var inner in FindArrayPatterns(element))
                            yield return inner;
                    break;

                case ArrayPatternSegmentExpression segment:
                    foreach (var inner in FindArrayPatterns(segment.Element))
                        yield return inner;
                    break;

                case ObjectLiteralExpression obj:
                    foreach (var property in obj.Properties)
                        foreach (var array in FindArrayPatterns(property.PropertyValue))
                            yield return array;
                    break;
            }
        }

        /// <summary>
        /// Finds the values that a pattern in #is is made of: the pattern itself, unless it's an array or object pattern,
        /// and otherwise each element of an array pattern, the element of a segment, and each property's value in an
        /// object pattern, at any depth. A part of one of these values, such as an index (e.g. the "/a/" of "@x[/a/]") or
        /// a method's argument, isn't a part of the pattern.
        /// </summary>
        public static IEnumerable<Expression> FindPatternValues(Expression pattern)
        {
            IEnumerable<Expression>? parts = pattern switch
            {
                ArrayLiteralExpression array => array.Elements,
                ArrayPatternSegmentExpression segment => new[] { segment.Element },
                ObjectLiteralExpression obj => obj.Properties.Select(x => x.PropertyValue),
                _ => null
            };

            if (parts is null)
            {
                yield return pattern;

                yield break;
            }

            foreach (var part in parts)
                foreach (var value in FindPatternValues(part))
                    yield return value;
        }

        /// <summary>
        /// Gets whether an expression is a property or index of a variable (e.g. "@x.total", "@x[0]" or "@x[1..3]"), which
        /// can't be a part of a pattern, with the variable's name. Only a variable on its own can be.
        /// </summary>
        public static bool IsVariablePropertyOrIndex(Expression expression, out string variableName)
        {
            variableName = expression switch
            {
                PropertyDereferenceExpression dereference => dereference.Variable.Name,
                SlicedVariableExpression sliced => sliced.Variable.Name,
                _ => string.Empty
            };

            return variableName.Length > 0;
        }

        /// <summary>
        /// Finds the segments of an array pattern whose bounds can never match an array, given the parts of the pattern
        /// around them, with why. Only bounds that are written as numbers are checked, and only against those anchored
        /// the same way (from the start, or from the end with "^"), since others depend on the array.
        /// </summary>
        public static IEnumerable<(ArrayPatternSegmentExpression Segment, string Reason)> FindBoundsThatNeverMatch(ArrayLiteralExpression pattern)
        {
            var items = pattern.Elements.Select(x => new Item(x)).ToArray();
            var found = new List<(ArrayPatternSegmentExpression, string)>();

            void Report(Item item, string reason)
            {
                if (item.Segment != null && !found.Any(x => ReferenceEquals(x.Item1, item.Segment)))
                {
                    found.Add((item.Segment, reason));
                }
            }

            foreach (var item in items.Where(x => x.Segment != null))
            {
                if (item.Start is long start && item.End is long end && item.IsStartFromEnd == item.IsEndFromEnd && Width(start, end, item.IsStartFromEnd) < 1)
                {
                    Report(item, "its range covers no elements, and a segment matches at least one");
                }
            }

            // From the start: where each part begins, exactly when the parts before it have fixed widths, and at least.

            long? exactPosition = 0;
            long minimumPosition = 0;

            foreach (var item in items)
            {
                if (item.Start is long start && !item.IsStartFromEnd)
                {
                    if (exactPosition is long exact && start != exact)
                    {
                        Report(item, $"it starts at index {Format(start)}, but the parts of the pattern before it always end at index {Format(exact)}");
                    }
                    else if (start < minimumPosition)
                    {
                        Report(item, $"it starts at index {Format(start)}, but the parts of the pattern before it need at least {Format(minimumPosition)} elements");
                    }

                    exactPosition = minimumPosition = start;
                }

                if (item.End is long end && !item.IsEndFromEnd)
                {
                    if (end < minimumPosition + 1)
                    {
                        Report(item, $"it ends at index {Format(end)}, which leaves no element for it after the parts of the pattern before it");
                    }

                    exactPosition = minimumPosition = end;
                }
                else
                {
                    minimumPosition += item.MinimumWidth;
                    exactPosition = item.IsFixedWidth ? exactPosition + item.MinimumWidth : null;
                }
            }

            // From the end, with "^": how many elements follow each part, exactly when the parts after it have fixed widths,
            // and at least.

            long? exactAfter = 0;
            long minimumAfter = 0;

            foreach (var item in items.Reverse())
            {
                if (item.End is long end && item.IsEndFromEnd)
                {
                    if (exactAfter is long exact && end != exact)
                    {
                        Report(item, $"it ends {Format(end)} elements before the end, but the parts of the pattern after it always match {Format(exact)} elements");
                    }
                    else if (end < minimumAfter)
                    {
                        Report(item, $"it ends {Format(end)} elements before the end, but the parts of the pattern after it need at least {Format(minimumAfter)} elements");
                    }

                    exactAfter = minimumAfter = end;
                }

                if (item.Start is long start && item.IsStartFromEnd)
                {
                    if (start < minimumAfter + 1)
                    {
                        Report(item, $"it starts {Format(start)} elements before the end, which leaves no element for it before the parts of the pattern after it");
                    }

                    exactAfter = minimumAfter = start;
                }
                else
                {
                    minimumAfter += item.MinimumWidth;
                    exactAfter = item.IsFixedWidth ? exactAfter + item.MinimumWidth : null;
                }
            }

            return found;
        }

        /// <summary>
        /// Finds the segments of an array pattern that can be shown to match exactly one element, whatever the array: those
        /// whose start and end are written as numbers anchored the same way and one apart (e.g. "_ in 1..2" or "_ in ^2..^1"),
        /// and those with a bound left out where the parts of the pattern on that side have fixed widths, so that it's one
        /// apart from the other bound too (e.g. the "_ in ..2" of "[_, _ in ..2, _ in ..]", which starts at index 1).
        /// </summary>
        public static ISet<ArrayPatternSegmentExpression> FindSegmentsOfOneElement(ArrayLiteralExpression pattern)
        {
            var items = pattern.Elements.Select(x => new Item(x)).ToArray();
            var found = new HashSet<ArrayPatternSegmentExpression>();

            // From the start: an omitted start is where the parts before it end, when they have fixed widths.

            long? exactPosition = 0;

            foreach (var item in items)
            {
                var start = item.Start is long explicitStart && !item.IsStartFromEnd ? explicitStart : item.IsStartOmitted ? exactPosition : null;

                if (item.Segment != null && start is long first && item.End is long end && !item.IsEndFromEnd && end - first == 1)
                {
                    found.Add(item.Segment);
                }

                if (item.Start is long startFromStart && !item.IsStartFromEnd)
                {
                    exactPosition = startFromStart;
                }

                exactPosition = item.End is long endFromStart && !item.IsEndFromEnd
                    ? endFromStart
                    : item.IsFixedWidth ? exactPosition + item.MinimumWidth : null;
            }

            // From the end, with "^": an omitted end is where the parts after it begin, when they have fixed widths.

            long? exactAfter = 0;

            foreach (var item in items.Reverse())
            {
                var end = item.End is long explicitEnd && item.IsEndFromEnd ? explicitEnd : item.IsEndOmitted ? exactAfter : null;

                if (item.Segment != null && end is long last && item.Start is long start && item.IsStartFromEnd && start - last == 1)
                {
                    found.Add(item.Segment);
                }

                if (item.End is long endFromEnd && item.IsEndFromEnd)
                {
                    exactAfter = endFromEnd;
                }

                exactAfter = item.Start is long startFromEnd && item.IsStartFromEnd
                    ? startFromEnd
                    : item.IsFixedWidth ? exactAfter + item.MinimumWidth : null;
            }

            return found;
        }

        public static string Describe(ArrayPatternSegmentExpression segment)
        {
            return $"{DescribeElement(segment.Element)} in {DescribeRange(segment.Range)}";
        }

        public static string DescribeRange(RangeExpression range)
        {
            var start = range.IsStartOmitted ? string.Empty : DescribeIndex(range.StartIndex);
            var end = range.IsEndOmitted ? string.Empty : DescribeIndex(range.EndIndex);

            return $"{start}..{end}";
        }

        private static long Width(long start, long end, bool isFromEnd) => isFromEnd ? start - end : end - start;

        private static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

        private static string DescribeIndex(RangeIndexExpression index)
        {
            var value = index.Index is LiteralExpression literal ? literal.Value : index.Index is RangeVariableExpression variable ? variable.Name : "…";

            return (index.IsOffsetFromEnd ? "^" : string.Empty) + value;
        }

        private static string DescribeElement(Expression element)
        {
            return element switch
            {
                DiscardExpression _ => "_",
                RangeVariableExpression variable => variable.Name,
                LiteralExpression literal when literal.Type == typeof(string) => $"'{literal.Value}'",
                LiteralExpression literal => literal.Value ?? "null",
                ArrayLiteralExpression _ => "[…]",
                ObjectLiteralExpression _ => "{…}",
                _ => "…"
            };
        }

        /// <summary>
        /// A part of an array pattern, with the bounds of a segment that are written as whole numbers.
        /// </summary>
        private sealed class Item
        {
            public ArrayPatternSegmentExpression? Segment { get; }
            public long? Start { get; }
            public bool IsStartFromEnd { get; }
            public long? End { get; }
            public bool IsEndFromEnd { get; }
            public bool IsStartOmitted { get; }
            public bool IsEndOmitted { get; }

            /// <summary>
            /// Gets the fewest elements the part matches: one for a single element, and for a segment, at least one, or
            /// exactly as many as its range covers when both of its bounds are numbers anchored the same way.
            /// </summary>
            public long MinimumWidth { get; }

            /// <summary>
            /// Gets whether the part always matches the same number of elements.
            /// </summary>
            public bool IsFixedWidth { get; }

            public Item(Expression element)
            {
                MinimumWidth = 1;
                IsFixedWidth = true;

                if (!(element is ArrayPatternSegmentExpression segment))
                {
                    return;
                }

                Segment = segment;
                IsFixedWidth = false;
                IsStartOmitted = segment.Range.IsStartOmitted;
                IsEndOmitted = segment.Range.IsEndOmitted;

                if (!segment.Range.IsStartOmitted && NumberOf(segment.Range.StartIndex) is long start)
                {
                    Start = start;
                    IsStartFromEnd = segment.Range.StartIndex.IsOffsetFromEnd;
                }

                if (!segment.Range.IsEndOmitted && NumberOf(segment.Range.EndIndex) is long end)
                {
                    End = end;
                    IsEndFromEnd = segment.Range.EndIndex.IsOffsetFromEnd;
                }

                if (Start is long first && End is long last && IsStartFromEnd == IsEndFromEnd && Width(first, last, IsStartFromEnd) >= 1)
                {
                    MinimumWidth = Width(first, last, IsStartFromEnd);
                    IsFixedWidth = true;
                }
            }

            private static long? NumberOf(RangeIndexExpression index)
            {
                return index.Index is LiteralExpression literal && literal.Type == typeof(long) && long.TryParse(literal.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                    ? number
                    : (long?)null;
            }
        }
    }
}
