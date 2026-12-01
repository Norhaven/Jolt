using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Expressions
{
    public sealed class RangeExpression : Expression
    {
        public RangeIndexExpression StartIndex { get; }
        public RangeIndexExpression EndIndex { get; }

        /// <summary>
        /// Gets whether this is a single index (e.g. "[1]") rather than a range (e.g. "[1..2]"), in which case the
        /// start and end are the same index.
        /// </summary>
        public bool IsSingleIndex => ReferenceEquals(StartIndex, EndIndex);

        /// <summary>
        /// Gets whether the range's start was left out (e.g. "..3"), in which case it's the start of what it applies to
        /// (index 0 for a slice, or where the previous element ended for an array pattern's segment).
        /// </summary>
        internal bool IsStartOmitted { get; set; }

        /// <summary>
        /// Gets whether the range's end was left out (e.g. "1.."), in which case it's the end of what it applies to.
        /// </summary>
        internal bool IsEndOmitted { get; set; }

        public RangeExpression(RangeIndexExpression startIndex, RangeIndexExpression endIndex)
        {
            StartIndex = startIndex;
            EndIndex = endIndex;
        }
    }
}
