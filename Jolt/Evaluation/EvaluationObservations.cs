using Jolt.Expressions;
using Jolt.Parsing;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Jolt.Evaluation
{
    /// <summary>
    /// Times the expressions that a transformer evaluates and passes them to the <see cref="IEvaluationObserver"/> set with
    /// <see cref="JoltOptions.WithEvaluationObserver"/>, keeping track of which JSON string is being evaluated and how much
    /// of each expression's time was spent in the parts of it that were observed separately.
    /// </summary>
    internal sealed class EvaluationObservations
    {
        private readonly IEvaluationObserver _observer;

        // What's being evaluated in the transformation running in the current flow of execution (which follows a call
        // through async code), so that transformations running at the same time on a shared transformer each have their
        // own. It's set when the transformation's first JSON string starts being evaluated, and cleared when it ends.
        private readonly AsyncLocal<Evaluating?> _evaluating = new AsyncLocal<Evaluating?>();

        public EvaluationObservations(IEvaluationObserver observer)
        {
            _observer = observer;
        }

        /// <summary>
        /// Gets whether the expressions being evaluated now are observed, which they are within a JSON string of the transformer.
        /// </summary>
        public bool IsObserving => _evaluating.Value is Evaluating evaluating && evaluating.Strings.Count > 0 && evaluating.Strings.Peek().Origin != null;

        /// <summary>
        /// Notes that the JSON string at an origin is being evaluated until the result is disposed. With a null origin, the
        /// text being evaluated isn't in the transformer, so it isn't observed.
        /// </summary>
        public IDisposable EvaluatingString(EvaluationOrigin? origin, bool isPropertyName)
        {
            var evaluating = _evaluating.Value;

            if (evaluating is null)
            {
                _evaluating.Value = evaluating = new Evaluating();
            }

            evaluating.Strings.Push((origin, isPropertyName));

            return new Ending(() =>
            {
                evaluating.Strings.Pop();

                // Nothing is kept once the transformation's outermost string ends, so a flow that later runs another
                // transformation, or starts tasks that do, never shares this one's state.
                if (evaluating.Strings.Count == 0)
                {
                    _evaluating.Value = null;
                }
            });
        }

        /// <summary>
        /// Evaluates the whole of a JSON string's expression, observing it when its string is observed.
        /// </summary>
        public EvaluationResult ObserveExpression(Func<EvaluationResult> evaluate)
        {
            if (!IsObserving)
            {
                return evaluate();
            }

            var startedAt = Begin();
            EvaluationResult? result = default;
            Exception? error = default;

            try
            {
                result = evaluate();

                return result;
            }
            catch (Exception ex)
            {
                error = ex;
                throw;
            }
            finally
            {
                // A property name that only declares a variable or starts a statement (e.g. "@x") has no value of its
                // own, since its property's value gives it one, so only its time is counted.

                End(startedAt, EvaluationObservationKind.Expression, default, result?.TransformedToken, error, report: result?.IsValuePendingEvaluation != true);
            }
        }

        /// <summary>
        /// Starts timing an expression, returning the timestamp to give to <see cref="End"/> when it's finished.
        /// </summary>
        public long Begin()
        {
            _evaluating.Value!.ChildTicks.Push(0L);

            return Stopwatch.GetTimestamp();
        }

        public void End(long startedAt, EvaluationObservationKind kind, ExpressionSpan? span, object? value, Exception? error, bool report = true)
        {
            var elapsedTicks = Stopwatch.GetTimestamp() - startedAt;
            var evaluating = _evaluating.Value!;
            var childTicks = evaluating.ChildTicks.Pop();

            if (evaluating.ChildTicks.Count > 0)
            {
                evaluating.ChildTicks.Push(evaluating.ChildTicks.Pop() + elapsedTicks);
            }

            var (origin, isPropertyName) = evaluating.Strings.Peek();

            if (origin is null || !report)
            {
                return;
            }

            var observation = new EvaluationObservation(
                origin.TransformerName,
                origin.Segments,
                isPropertyName,
                span,
                kind,
                error is null ? value : null,
                ToTimeSpan(elapsedTicks),
                ToTimeSpan(Math.Max(0L, elapsedTicks - childTicks)),
                error);

            _observer.OnEvaluated(observation);
        }

        /// <summary>
        /// Gets the kind of observation for an expression, or null for an expression that isn't observed on its own
        /// (e.g. a literal, whose value is already written, or a lambda, whose body is observed each time it's run).
        /// </summary>
        public static EvaluationObservationKind? GetKindOf(Expression expression)
        {
            switch (expression)
            {
                case MethodCallExpression _:
                    return EvaluationObservationKind.MethodCall;
                case RangeVariableExpression _:
                    return EvaluationObservationKind.Variable;
                case PathExpression _:
                    return EvaluationObservationKind.Path;
                case PropertyDereferenceExpression _:
                    return EvaluationObservationKind.PropertyDereference;
                case SlicedVariableExpression _:
                    return EvaluationObservationKind.Index;
                case BinaryExpression _:
                    return EvaluationObservationKind.Operator;
                case LogicalNotExpression _:
                    return EvaluationObservationKind.LogicalNot;
                case ArrayLiteralExpression _:
                    return EvaluationObservationKind.ArrayLiteral;
                case ObjectLiteralExpression _:
                    return EvaluationObservationKind.ObjectLiteral;
                case InterpolatedStringExpression _:
                    return EvaluationObservationKind.InterpolatedString;
                default:
                    return null;
            }
        }

        private static TimeSpan ToTimeSpan(long stopwatchTicks) =>
            TimeSpan.FromTicks((long)(stopwatchTicks * ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency)));

        private sealed class Evaluating
        {
            // The JSON strings being evaluated, innermost last, e.g. a loop's template within the property that calls
            // #foreach. A null origin is text that isn't in the transformer (e.g. what #eval() is given), whose parts
            // aren't observed.
            public Stack<(EvaluationOrigin? Origin, bool IsPropertyName)> Strings { get; } = new Stack<(EvaluationOrigin?, bool)>();

            // The time spent in each expression being evaluated that was observed separately, innermost last.
            public Stack<long> ChildTicks { get; } = new Stack<long>();
        }

        private sealed class Ending : IDisposable
        {
            private Action? _end;

            public Ending(Action end)
            {
                _end = end;
            }

            public void Dispose()
            {
                _end?.Invoke();
                _end = null;
            }
        }
    }
}
