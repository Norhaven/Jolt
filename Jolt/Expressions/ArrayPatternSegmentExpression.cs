using System;

namespace Jolt.Expressions
{
    /// <summary>
    /// Represents a segment of an array pattern in #is, which matches a run of one or more elements that each match its
    /// element (e.g. the "2 in ..^3" of "[1, 2 in ..^3, _, 5, 6]"). The range gives the run's bounds as indexes into the
    /// matched array, where a start that's left out is where the previous part of the pattern ended, and an end that's
    /// left out is as far as the rest of the pattern allows.
    /// </summary>
    public sealed class ArrayPatternSegmentExpression : Expression
    {
        /// <summary>
        /// Gets what each element of the run must match: a literal, a discard ("_"), or a variable, which captures the
        /// run as an array when it isn't already declared.
        /// </summary>
        public Expression Element { get; }

        /// <summary>
        /// Gets the bounds of the run within the matched array.
        /// </summary>
        public RangeExpression Range { get; }

        public ArrayPatternSegmentExpression(Expression element, RangeExpression range)
        {
            Element = element;
            Range = range;
        }
    }
}
