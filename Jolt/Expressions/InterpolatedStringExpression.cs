using System;
using System.Collections.Generic;
using System.Linq;

namespace Jolt.Expressions
{
    /// <summary>
    /// Represents a string literal with expressions interpolated in it (e.g. 'Hello {@x.name}!'), whose value is its
    /// parts joined together as text.
    /// </summary>
    public sealed class InterpolatedStringExpression : Expression
    {
        /// <summary>
        /// Gets the parts of the string in the order they're written, where text is a string <see cref="LiteralExpression"/>
        /// and anything else is an expression that was between "{" and "}".
        /// </summary>
        public Expression[] Parts { get; }

        public InterpolatedStringExpression(IEnumerable<Expression> parts)
        {
            Parts = parts.ToArray();
        }
    }
}
