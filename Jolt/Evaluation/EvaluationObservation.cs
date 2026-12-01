using Jolt.Exceptions;
using Jolt.Parsing;
using System;
using System.Collections.Generic;

namespace Jolt.Evaluation
{
    /// <summary>
    /// Describes the kind of expression that an <see cref="EvaluationObservation"/> is about.
    /// </summary>
    public enum EvaluationObservationKind
    {
        /// <summary>
        /// A whole expression, which is all of a JSON string in the transformer (a property name or value).
        /// </summary>
        Expression,

        /// <summary>
        /// A method call (e.g. "#valueOf($.a)"), including any pipe into it.
        /// </summary>
        MethodCall,

        /// <summary>
        /// A variable (e.g. "@x").
        /// </summary>
        Variable,

        /// <summary>
        /// A JSON Path (e.g. "$.items"), whose value is the one at that path, starting from the root.
        /// </summary>
        Path,

        /// <summary>
        /// A property dereference of a variable or method result (e.g. "@x.name").
        /// </summary>
        PropertyDereference,

        /// <summary>
        /// An index or slice of a variable (e.g. "@x[0]" or "@x[1..3]").
        /// </summary>
        Index,

        /// <summary>
        /// A binary operator and its operands (e.g. "@a + @b").
        /// </summary>
        Operator,

        /// <summary>
        /// A logical NOT and its operand (e.g. "!@a").
        /// </summary>
        LogicalNot,

        /// <summary>
        /// An array literal (e.g. "[1, @a]").
        /// </summary>
        ArrayLiteral,

        /// <summary>
        /// An object literal (e.g. "{ 'a': @a }").
        /// </summary>
        ObjectLiteral,

        /// <summary>
        /// A string literal with expressions interpolated in it (e.g. "'Hello {@x.name}'").
        /// </summary>
        InterpolatedString
    }

    /// <summary>
    /// An observation of an expression that a transformer evaluated, which an <see cref="IEvaluationObserver"/> receives.
    /// </summary>
    public sealed class EvaluationObservation
    {
        internal EvaluationObservation(
            string transformerName,
            IReadOnlyList<object> pathSegments,
            bool isPropertyName,
            ExpressionSpan? span,
            EvaluationObservationKind kind,
            object? value,
            TimeSpan elapsed,
            TimeSpan selfElapsed,
            Exception? error)
        {
            TransformerName = transformerName;
            PathSegments = pathSegments;
            IsPropertyName = isPropertyName;
            Span = span;
            Kind = kind;
            Value = value;
            Elapsed = elapsed;
            SelfElapsed = selfElapsed;
            Error = error;
        }

        /// <summary>
        /// Gets the name of the transformer that the expression is in, which is "Root" for the one being run, or the name
        /// that a #transformWith() call used for one that it ran.
        /// </summary>
        public string TransformerName { get; }

        /// <summary>
        /// Gets where the JSON string holding the expression is in the transformer, as the property names (strings) and
        /// array indexes (integers) leading to it from the transformer's root. This is where it's written in the
        /// transformer, even for a loop's template, which is copied for each item, or a property whose name was evaluated.
        /// </summary>
        public IReadOnlyList<object> PathSegments { get; }

        /// <summary>
        /// Gets whether the expression is the property's name, rather than its value.
        /// </summary>
        public bool IsPropertyName { get; }

        /// <summary>
        /// Gets where the expression is within its JSON string, or null for the whole string (a <see cref="EvaluationObservationKind.Expression"/>)
        /// or when it isn't known.
        /// </summary>
        public ExpressionSpan? Span { get; }

        /// <summary>
        /// Gets the kind of expression that was evaluated.
        /// </summary>
        public EvaluationObservationKind Kind { get; }

        /// <summary>
        /// Gets what the expression evaluated to: an <see cref="Structure.IJsonToken"/>, a plain value (e.g. a number,
        /// string or boolean), or null. This is null when the expression failed.
        /// </summary>
        public object? Value { get; }

        /// <summary>
        /// Gets how long the expression took, including the parts of it.
        /// </summary>
        public TimeSpan Elapsed { get; }

        /// <summary>
        /// Gets how long the expression took, leaving out the parts of it that were observed separately (e.g. a method
        /// call's arguments, or the expressions in a loop's template).
        /// </summary>
        public TimeSpan SelfElapsed { get; }

        /// <summary>
        /// Gets the exception that the expression failed with, or null when it succeeded.
        /// </summary>
        public Exception? Error { get; }

        /// <summary>
        /// Gets the Jolt error code (e.g. "JLT587") of the exception that the expression failed with, when it's a Jolt exception.
        /// </summary>
        public string? ErrorCode => Error is JoltException jolt ? Extensions.DescriptiveExtensions.GetDescription(jolt.Code) : null;
    }
}
