using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Structure
{
    /// <summary>
    /// Represents the type of issue encountered.
    /// </summary>
    public enum ValidationIssueType
    {
        Unknown,
        SyntaxError,
        UnknownMethod,
        ArgumentCountMismatch,
        InvalidMethodContext, // For example, using a property value-only method in a property name.
        UndeclaredVariable,
        UnsafeMethodUsage,
        MissingTransformerReference,
        InvalidLambdaShape,
        InvalidPattern, // For example, an array pattern segment whose bounds can never match an array.
        InvalidArgument, // For example, a regex literal given to a parameter that doesn't take a pattern.
        InvalidMatchCase // For example, a case of a #match block with more than one property.
    }
}
