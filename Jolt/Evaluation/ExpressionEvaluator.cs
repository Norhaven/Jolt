using Jolt.Evaluation.Matching;
using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using Jolt.Library;
using Jolt.Library.StandardLibrary;
using Jolt.Parsing;
using Jolt.Structure;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Jolt.Evaluation
{
    public sealed class ExpressionEvaluator : IExpressionEvaluator
    {
        private const string PatternMethodName = "is";

        private readonly JoltOptions _options;

        public ExpressionEvaluator(JoltOptions options)
        {
            _options = options;

            if (options.EvaluationObserver != null)
            {
                Observations = new EvaluationObservations(options.EvaluationObserver);
            }
        }

        /// <summary>
        /// Gets what passes the expressions evaluated to the options' evaluation observer, or null when there isn't one.
        /// </summary>
        internal EvaluationObservations? Observations { get; }

        /// <summary>
        /// Gets the options that this evaluator was created with.
        /// </summary>
        internal JoltOptions Options => _options;

        public EvaluationResult Evaluate(EvaluationContext context)
        {
            var result = EvaluateExpression(context.Expression, context, isRootExpression: true);

            // A path on its own (e.g. a lambda body or the branch of an #if) gives the value at that path.

            result = context.ResolveQueryPathIfPresent(result);

            if (result is EvaluationResult evaluationResult)
            {
                return evaluationResult;
            }

            if (result is IJsonToken token)
            {
                return new EvaluationResult(context.Token.PropertyName, default, token, rangeVariable: context.Token.ParentRangeVariable);
            }

            if (result is RangeVariable range)
            {
                // When the variable already has a value that means that we're just directly using whatever variable
                // we have as the result of the property value evaluation and that should take precedence over any
                // existing transformer token. Otherwise, fall back to using the literal value to allow for setting
                // variables with literal values as well as expression results.

                var isValuePendingEvaluation = context.Mode == EvaluationMode.PropertyName && range.Value is null;

                var actualTransformerToken = isValuePendingEvaluation ? context.Token.CurrentTransformerToken : range.Value;

                return new EvaluationResult(context.Token.PropertyName, default, actualTransformerToken, isValuePendingEvaluation, range);
            }

            if (result is DereferencedPath path)
            {
                return new EvaluationResult(context.Token.PropertyName, default, path.ObtainableToken);
            }

            return new EvaluationResult(context.Token.PropertyName, default, context.JsonContext.JsonTokenReader.CreateTokenFrom(result));
        }

        private object? EvaluateExpression(Expression expression, EvaluationContext context, bool isRootExpression = false)
        {
            var observations = Observations;

            // A variable that's a whole property name declares it (e.g. "@x"), so it has no value to observe yet.

            // Expressions made while evaluating (e.g. to index a variable) aren't in the text, so they have no location to observe.

            var isDeclaration = isRootExpression && context.Mode == EvaluationMode.PropertyName && expression is RangeVariableExpression;
            var isInText = expression.Extent != null || expression.Span != null;

            if (observations is null || !observations.IsObserving || isDeclaration || !isInText || !(EvaluationObservations.GetKindOf(expression) is EvaluationObservationKind kind))
            {
                return DispatchExpression(expression, context, isRootExpression);
            }

            return Observe(observations, kind, expression, context, () => DispatchExpression(expression, context, isRootExpression));
        }

        /// <summary>
        /// Runs a method call whose result is piped into another, observing it as a part of the chain.
        /// </summary>
        private object? ExecutePipedMethodCall(MethodCallExpression call, EvaluationContext context)
        {
            var observations = Observations;

            if (observations is null || !observations.IsObserving)
            {
                return ExecuteMethodCall(call, context, isRootExpression: false);
            }

            return Observe(observations, EvaluationObservationKind.MethodCall, call, context, () => ExecuteMethodCall(call, context, isRootExpression: false));
        }

        private static object? Observe(EvaluationObservations observations, EvaluationObservationKind kind, Expression expression, EvaluationContext context, Func<object?> evaluate)
        {
            var startedAt = observations.Begin();
            object? result = default;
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
                observations.End(startedAt, kind, expression.Extent ?? expression.Span, error is null ? ToObservedValue(result, context) : default, error);
            }
        }

        /// <summary>
        /// Gets the value that an evaluation observer is given for an expression's result, which is the value it stands
        /// for (e.g. the token at a path, or a variable's value) rather than how the evaluator carries it.
        /// </summary>
        private static object? ToObservedValue(object? result, EvaluationContext context)
        {
            try
            {
                return result switch
                {
                    QueryPathReference path => context.SelectTokenAt(path),
                    EvaluationResult evaluation => evaluation.TransformedToken,
                    RangeVariable variable => variable.Value,
                    DereferencedPath path => path.MissingPaths.Length > 0 ? default : path.ObtainableToken,
                    SkippedChain _ => default,
                    _ => result
                };
            }
            catch (Exception)
            {
                // Showing the value mustn't change whether the transformation succeeds.

                return default;
            }
        }

        private object? DispatchExpression(Expression expression, EvaluationContext context, bool isRootExpression)
        {
            return expression switch
            {
                RangeExpression range => EvaluateRange(range, context),
                RangeVariableExpression range => UnwrapRangeVariable(range, context),
                PropertyDereferenceExpression dereference => UnwrapDereferenceChain(dereference, context),
                SlicedVariableExpression slicedVariable => UnwrapSlicedVariable(slicedVariable, context, isRootExpression),
                EnumerateAsVariableExpression enumerate => UnwrapEnumeration(enumerate, context),
                VariableAliasExpression variable => UnwrapVariableAlias(variable, context),
                LiteralExpression literal => UnwrapLiteralValue(literal, context),
                InterpolatedStringExpression interpolated => EvaluateInterpolatedString(interpolated, context),
                RegexLiteralExpression regex => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter, regex.Text).WithSpan(regex.Span),
                ArrayPatternSegmentExpression segment => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseArrayPatternSegmentOutsideOfArrayPattern, ArrayPatternSegments.Describe(segment)),
                PathExpression path => ExtractPath(path, context),
                MethodCallExpression call => EndChain(ExecuteMethodCall(call, context, isRootExpression)),
                BinaryExpression binary => EvaluateBinaryExpression(binary, context),
                LambdaMethodExpression lambda => EvaluateLambdaExpression(lambda, context),
                ArrayLiteralExpression array => EvaluateArrayLiteral(array, context),
                ObjectLiteralExpression obj => EvaluateObjectLiteral(obj, context),
                LogicalNotExpression not => EvaluateLogicalNotExpression(not, context),
                TypeLiteralExpression type => UnwrapTypeLiteral(type, context),
                DiscardExpression discard => UnwrapDiscard(discard, context),
                _ => default
            };
        }

        /// <summary>
        /// Evaluates a string literal with expressions interpolated in it (e.g. 'Hello {@x.name}!'), giving its text with
        /// the text of each expression's value in its place.
        /// </summary>
        private string EvaluateInterpolatedString(InterpolatedStringExpression interpolated, EvaluationContext context)
        {
            var text = new StringBuilder();

            foreach (var part in interpolated.Parts)
            {
                if (part is LiteralExpression literal && literal.Type == typeof(string))
                {
                    text.Append(literal.Value);

                    continue;
                }

                text.Append(ToInterpolatedText(EvaluateExpression(part, context), context));
            }

            return text.ToString();
        }

        /// <summary>
        /// Gets the text that an interpolated expression's value is written as in a string literal. Text is written as it
        /// is, null (including a missing value) as nothing, a boolean as "true" or "false", a number as it's written in
        /// JSON, and an object or array as its JSON.
        /// </summary>
        private static string ToInterpolatedText(object? result, EvaluationContext context)
        {
            var value = result switch
            {
                EvaluationResult evaluation => evaluation.TransformedToken,
                QueryPathReference path => context.SelectTokenAt(path),
                RangeVariable variable => variable.Value,
                DereferencedPath path => path.MissingPaths.Length > 0 ? default : path.ObtainableToken,
                SkippedChain _ => default,
                _ => result
            };

            if (value is IJsonToken token && !(token is IJsonObject) && !(token is IJsonArray))
            {
                value = token.AsValue().ToTypeOf<object>();
            }

            return value switch
            {
                null => string.Empty,
                string text => text,
                bool boolean => boolean ? "true" : "false",
                double number => number.ToString("R", CultureInfo.InvariantCulture),
                float number => number.ToString("R", CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                var other => other.ToString() ?? string.Empty
            };
        }

        private object? EvaluateLogicalNotExpression(LogicalNotExpression not, EvaluationContext context)
        {
            var expressionResult = ResolveOperandValue(EvaluateExpression(not.Operand, context).UnwrapWith(context.JsonContext.JsonTokenReader), context);

            if (!(expressionResult is bool value))
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateLogicalNotExpressionWithNonBooleanOperand, expressionResult?.GetType());
            }

            return !value;
        }

        private object? EvaluateArrayLiteral(ArrayLiteralExpression array, EvaluationContext context)
        {
            if (array.Elements.Length == 0)
            {
                return context.CreateArrayFrom(Array.Empty<IJsonToken>());
            }

            var jsonElements = array.Elements
                .Select(element => element is ArrayPatternSegmentExpression segment
                    ? EvaluatePatternSegment(segment, context)
                    : EvaluatePatternElement(element, context))
                .ToArray();

            return context.CreateArrayFrom(jsonElements);
        }

        private object? EvaluateObjectLiteral(ObjectLiteralExpression obj, EvaluationContext context)
        {
            var jsonProperties = from property in obj.Properties
                                 let propertyName = property.PropertyName
                                 select new KeyValuePair<string, IJsonToken>(propertyName, EvaluatePatternElement(property.PropertyValue, context)!);

            return context.CreateTokenFrom(jsonProperties.ToDictionary(x => x.Key, x => x.Value));
        }

        /// <summary>
        /// Evaluates an element of an array literal, a property value of an object literal, or a segment's element. Within
        /// a pattern in #is, a regex literal there is a marker that matches a string (see <see cref="PatternMarkers"/>),
        /// and an array or object literal is part of the same pattern. Anything else is a value of its own, so a regex
        /// literal within it, such as an index (e.g. "@x[/a/]"), isn't part of the pattern.
        /// </summary>
        private IJsonToken? EvaluatePatternElement(Expression element, EvaluationContext context)
        {
            if (context.IsWithinPattern && element is RegexLiteralExpression regex)
            {
                return PatternMarkers.CreateRegex(context.JsonContext.JsonTokenReader, regex.Regex);
            }

            if (context.IsWithinPattern)
            {
                ThrowIfVariablePropertyOrIndex(element, context);
            }

            var isPartOfPattern = element is ArrayLiteralExpression || element is ObjectLiteralExpression;
            var elementContext = context.WithinPattern(context.IsWithinPattern && isPartOfPattern);

            return ToPatternToken(EvaluateExpression(element, elementContext), elementContext);
        }

        /// <summary>
        /// Raises an error for a property or index of a variable (e.g. "@x.total" or "@x[0]") as a part of a pattern in
        /// #is, since only a variable on its own can be one. A value's parts are tested with #given instead.
        /// </summary>
        private static void ThrowIfVariablePropertyOrIndex(Expression expression, EvaluationContext context)
        {
            if (ArrayPatternSegments.IsVariablePropertyOrIndex(expression, out var variableName))
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToMatchAgainstVariablePropertyOrIndexInPattern, variableName)
                    .WithSpan(expression.Extent ?? expression.Span);
            }
        }

        /// <summary>
        /// Gets the JSON for an element of an array literal or a property value of an object literal. Within a pattern in
        /// #is, a discard ("_") or a variable that isn't declared yet stands for any value rather than a value of its own,
        /// so a marker for it takes its place (see <see cref="PatternMarkers"/>).
        /// </summary>
        private static IJsonToken? ToPatternToken(object? value, EvaluationContext context)
        {
            var reader = context.JsonContext.JsonTokenReader;

            return value switch
            {
                RangeVariable variable when !context.Scope.ContainsVariable(variable.Name) => PatternMarkers.CreateCapture(reader, variable.Name),
                MatchDiscard discard when discard.Kind == MatchKind.Discard => PatternMarkers.CreateDiscard(reader),
                _ => context.CreateTokenFrom(context.ResolveQueryPathIfPresent(value))
            };
        }

        /// <summary>
        /// Evaluates an array pattern's segment (e.g. "2 in ..^3") into the marker that #is matches with, which has what
        /// each element of the run must match and the run's bounds. A segment only describes elements to match, so it
        /// can only be used in a pattern.
        /// </summary>
        private IJsonToken? EvaluatePatternSegment(ArrayPatternSegmentExpression segment, EvaluationContext context)
        {
            if (!context.Token.IsWithinMatchBlock)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseArrayPatternSegmentOutsideOfArrayPattern, ArrayPatternSegments.Describe(segment));
            }

            var element = EvaluatePatternElement(segment.Element, context);
            var (left, right) = EvaluateRangeIndexes(segment.Range, context.WithinPattern(false));

            var start = segment.Range.IsStartOmitted ? SegmentBound.Omitted : new SegmentBound(left, segment.Range.StartIndex.IsOffsetFromEnd);
            var end = segment.Range.IsEndOmitted ? SegmentBound.Omitted : new SegmentBound(right, segment.Range.EndIndex.IsOffsetFromEnd);

            return PatternMarkers.CreateSegment(context.JsonContext.JsonTokenReader, element, start, end);
        }

        private object? UnwrapEnumeration(EnumerateAsVariableExpression enumerate, EvaluationContext context)
        {
            var variable = UnwrapRangeVariable(enumerate.Variable, context);
            var source = EvaluateExpression(enumerate.EnumerationSource, context);

            var indexVariable = enumerate.Variable switch
            {
                RangeVariablePairExpression pair => UnwrapRangeVariable(pair.SecondVariable, context),
                _ => default
            };

            return new Enumeration(variable, source, indexVariable);
        }

        private object? UnwrapVariableAlias(VariableAliasExpression expression, EvaluationContext context)
        {
            var source = expression.IsSourceFromPath ? ExtractPath(expression.SourcePath, context) : UnwrapRangeVariable(expression.SourceVariable, context);
            var aliasVariable = UnwrapRangeVariable(expression.AliasVariable, context);

            return new VariableAlias(source, aliasVariable);
        }

        private object? UnwrapDiscard(DiscardExpression discard, EvaluationContext context)
        {
            return new MatchDiscard(MatchKind.Discard);
        }

        private object? UnwrapTypeLiteral(TypeLiteralExpression expression, EvaluationContext context)
        {
            return expression.TypeName switch
            {
                "array" => MatchCaseType.Array,
                "object" => MatchCaseType.Object,
                "string" => MatchCaseType.String,
                "integer" => MatchCaseType.Integer,
                "decimal" => MatchCaseType.Decimal,
                "boolean" => MatchCaseType.Boolean,
                "null" => MatchCaseType.Null,
                _ => default
            };
        }

        private object? EvaluateBinaryExpression(BinaryExpression binary, EvaluationContext context)
        {
            object? UnpackAsDereferencedPathIfPresent(object? potentialPath)
            {
                if (potentialPath is DereferencedPath path)
                {
                    // A missing property, or a chain skipped by a null-safe dereference, gives null.

                    return path.MissingPaths.Length > 0 ? null : path.ObtainableToken?.ToTypeOf<object>();
                }

                return potentialPath;
            }

            object? EvaluateOperand(Expression operand)
            {
                var result = EvaluateExpression(operand, context).UnwrapWith(context.JsonContext.JsonTokenReader);

                result = UnpackAsDereferencedPathIfPresent(result);

                return ResolveOperandValue(result, context);
            }

            var leftResult = EvaluateOperand(binary.Left);

            // The logical and null-coalescing operators only evaluate their right operand when the left one doesn't
            // already decide the result, so that the left can guard against something the right would fail on.

            if (binary.Operator == Operator.LogicalAnd || binary.Operator == Operator.LogicalOr)
            {
                if (!(leftResult is bool leftBool))
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateLogicalExpressionWithNonBooleanArgument, leftResult?.GetType(), binary.Operator);
                }

                if (binary.Operator == Operator.LogicalAnd && !leftBool)
                {
                    return false;
                }

                if (binary.Operator == Operator.LogicalOr && leftBool)
                {
                    return true;
                }

                var rightLogicalResult = EvaluateOperand(binary.Right);

                if (!(rightLogicalResult is bool rightBool))
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateLogicalExpressionWithNonBooleanArgument, rightLogicalResult?.GetType(), binary.Operator);
                }

                return rightBool;
            }

            if (binary.Operator == Operator.NullCoalescing)
            {
                return leftResult ?? EvaluateOperand(binary.Right);
            }

            var rightResult = EvaluateOperand(binary.Right);

            if (binary.IsComparison)
            {
                if (leftResult is null || rightResult is null)
                {
                    return binary.Operator switch
                    { 
                        Operator.Equals => leftResult is null && rightResult is null,
                        Operator.NotEquals => !(leftResult is null && rightResult is null),
                        _ => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithOperatorAndArguments, leftResult, binary.Operator, rightResult)
                    };
                }

                if (Numeric.IsSupported(leftResult))
                {
                    var left = new Numeric(leftResult);
                    var right = new Numeric(rightResult);

                    return binary.Operator switch
                    {
                        Operator.Equals => left.Equals(right),
                        Operator.NotEquals => !left.Equals(right),
                        Operator.GreaterThan => left.IsGreaterThan(right),
                        Operator.LessThan => left.IsLessThan(right),
                        Operator.GreaterThanOrEquals => left.IsGreaterThan(right) || left.Equals(right),
                        Operator.LessThanOrEquals => left.IsLessThan(right) || left.Equals(right),
                        _ => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithOperatorAndArguments, left, binary.Operator, right)
                    };
                }
                else if (leftResult is string leftText && rightResult is string rightText)
                {
                    // Strings are equal when their text is, or when both are dates and times of the same moment (e.g.
                    // "2024-01-15T10:30:00Z" and "2024-01-15T12:30:00+02:00"), and can only be ordered when both are
                    // dates and times. Text is compared first, so most strings are never parsed.

                    if (binary.Operator == Operator.Equals)
                    {
                        return DateTimeText.AreEqual(leftText, rightText);
                    }

                    if (binary.Operator == Operator.NotEquals)
                    {
                        return !DateTimeText.AreEqual(leftText, rightText);
                    }

                    if (!DateTimeText.TryCompare(leftText, rightText, out var comparison))
                    {
                        throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithOperatorAndArguments, leftResult, binary.Operator, rightResult);
                    }

                    return binary.Operator switch
                    {
                        Operator.GreaterThan => comparison > 0,
                        Operator.LessThan => comparison < 0,
                        Operator.GreaterThanOrEquals => comparison >= 0,
                        Operator.LessThanOrEquals => comparison <= 0,
                        _ => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithOperatorAndArguments, leftResult, binary.Operator, rightResult)
                    };
                }
                else
                {
                    return binary.Operator switch
                    {
                        Operator.Equals => leftResult.Equals(rightResult),
                        Operator.NotEquals => !leftResult.Equals(rightResult),
                        _ => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithOperatorAndArguments, leftResult, binary.Operator, rightResult)
                    };
                }
            }
            else
            {
                if (leftResult is null || rightResult is null)
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithNullArgument, binary.Operator);
                }

                if (leftResult is bool || rightResult is bool)
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithBooleanArgument, binary.Operator);
                }

                if (leftResult is string leftString && rightResult is string rightString)
                {
                    if (binary.Operator == Operator.Addition)
                    {
                        return leftString + rightString;
                    }

                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithOnlyStrings, binary.Operator);
                }

                if (Numeric.IsSupported(leftResult))
                {
                    var left = new Numeric(leftResult);
                    var right = new Numeric(rightResult);

                    // Dividing by zero has no result. Left to .NET, whole numbers would throw a DivideByZeroException and
                    // others would give Infinity or NaN, which can't be written to JSON, so it's reported for both.

                    if (binary.Operator.IsAnyOf(Operator.Division, Operator.Modulo) && right.IsZero)
                    {
                        throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToDivideByZero, binary.Operator == Operator.Division ? ExpressionToken.ForwardSlash : ExpressionToken.Percent);
                    }

                    return binary.Operator switch
                    {
                        Operator.Addition => left.Add(right),
                        Operator.Subtraction => left.Subtract(right),
                        Operator.Multiplication => left.Multiply(right),
                        Operator.Division => left.Divide(right),
                        Operator.Modulo => left.Modulo(right),
                        _ => default
                    };
                }

                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateExpressionWithMismatchedTypes, leftResult?.GetType(), binary.Operator, rightResult?.GetType());
            }
        }

        private LambdaMethod EvaluateLambdaExpression(LambdaMethodExpression lambda, EvaluationContext context)
        {
            var variable = UnwrapRangeVariable(lambda.Variable, context);
            var secondVariable = lambda.Variable is RangeVariablePairExpression pair ? UnwrapRangeVariable(pair.SecondVariable, context) : null;

            return new LambdaMethod(variable, secondVariable, lambda.Body);
        }

        private object ExtractPath(PathExpression path, EvaluationContext context)
        {
            return new QueryPathReference(path.PathQuery);
        }

        /// <summary>
        /// Gets the plain value of an operand, resolving a path or variable to the value it holds.
        /// </summary>
        private static object? ResolveOperandValue(object? value, EvaluationContext context)
        {
            return value switch
            {
                QueryPathReference path => context.SelectTokenAt(path)?.ToTypeOf<object>(),
                RangeVariable variable => variable.Value?.ToTypeOf<object>(),
                _ => value
            };
        }

        private Range EvaluateRange(RangeExpression range, EvaluationContext context)
        {
            var (left, right) = EvaluateRangeIndexes(range, context);

            var isIdenticalIndices = range.IsSingleIndex;
            var leftIndex = new Index((int)left, range.StartIndex.IsOffsetFromEnd);

            var rightIndex = (isIdenticalIndices, range.EndIndex.IsOffsetFromEnd) switch
            {
                (true, true) => new Index((int)right - 1, true),
                (true, false) => new Index((int)right + 1, false),
                (false, _) => new Index((int)right, range.EndIndex.IsOffsetFromEnd)
            };

            return new Range(leftIndex, rightIndex);
        }

        /// <summary>
        /// Evaluates the numbers at each end of a range, as written (e.g. 1 and 2 for "^1..^2").
        /// </summary>
        private (long Left, long Right) EvaluateRangeIndexes(RangeExpression range, EvaluationContext context)
        {
            var leftResult = EvaluateExpression(range.StartIndex.Index, context).UnwrapWith(context.JsonContext.JsonTokenReader);
            var rightResult = EvaluateExpression(range.EndIndex.Index, context).UnwrapWith(context.JsonContext.JsonTokenReader);

            if (leftResult is null || rightResult is null)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateRangeWithNullIndex, leftResult?.GetType(), rightResult?.GetType());
            }

            // A variable or dereferenced property gives the index that it holds (e.g. "@x.list[@y.position]").

            leftResult = UnwrapRangeIndex(leftResult);
            rightResult = UnwrapRangeIndex(rightResult);

            if (leftResult is null || rightResult is null)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateRangeWithNullIndex, leftResult?.GetType(), rightResult?.GetType());
            }

            if (leftResult is long left && rightResult is long right)
            {
                return (left, right);
            }

            throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToEvaluateRangeWithNonIntegerIndex, leftResult.GetType(), rightResult.GetType());
        }

        private static object? UnwrapRangeIndex(object result)
        {
            var token = result switch
            {
                RangeVariable variable => variable.Value,
                DereferencedPath path => path.ObtainableToken,
                _ => (object?)result
            };

            return token switch
            {
                IJsonToken json when ValueResolutionExtensions.IsNull(json) => null,
                IJsonToken json => json.ToTypeOf<long>(),
                var other => other
            };
        }

        private RangeVariable UnwrapRangeVariable(RangeVariableExpression range, EvaluationContext context)
        {
            if (!context.Scope.TryGetVariable(range.Name, out var variable))
            {
                return new RangeVariable(range.Name, range.ProvidesNullSafeAccess);
            }

            return variable;
        }

        private object? UnwrapSlicedVariable(SlicedVariableExpression slicedVariable, EvaluationContext context, bool isRootExpression)
        {
            var variable = UnwrapRangeVariable(slicedVariable.Variable, context);

            object? value = variable.Value switch
            {
                IJsonValue val when val.ValueType == JsonValueType.String => val.ToTypeOf<string>(),
                IJsonValue val when val.ValueType == JsonValueType.Null => null,
                IJsonArray array => array,
                _ => null
            };

            if (value is null)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.AttemptedToIndexOrSliceNullVariableValue, variable.Name);
            }

            return IndexOrSliceWithRange(slicedVariable.Range, variable.Value, context, isRootExpression);
        }

        private object? IndexOrSliceWithRange(RangeExpression indexOrSliceRange, IJsonToken value, EvaluationContext context, bool isRootExpression)
        {
            var closure = context.Scope.CreateClosureOver(value);

            var variableName = Guid.NewGuid().ToString();

            closure.AddOrUpdateVariable(new RangeVariable(variableName, value));

            try
            {
                if (value is IJsonValue val && val.IsString())
                {
                    EnsureWithinBounds(indexOrSliceRange, "a string", val.ToTypeOf<string>().Length, context);

                    var method = context.JsonContext.ReferenceResolver.GetMethod(nameof(StringAndArrayMethods.Substring).ToLowerInvariant());
                    var call = new MethodCallExpression(method, new Expression[] { new RangeVariableExpression(variableName), indexOrSliceRange });

                    return ExecuteMethodCall(call, context, isRootExpression);
                }
                else if (value is IJsonArray array)
                {
                    EnsureWithinBounds(indexOrSliceRange, "an array", array.Length, context);

                    var method = context.JsonContext.ReferenceResolver.GetMethod(nameof(StringAndArrayMethods.Slice).ToLowerInvariant());
                    var call = new MethodCallExpression(method, new Expression[] { new RangeVariableExpression(variableName), indexOrSliceRange });

                    var slice = ExecuteMethodCall(call, context, isRootExpression);

                    // A single index (e.g. "[1]") gives the element itself, while a range (e.g. "[1..2]") always gives an array.

                    return indexOrSliceRange.IsSingleIndex && slice is IJsonArray elements
                        ? elements.First()
                        : slice;
                }
                else
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.AttemptedToIndexOrSliceNonStringAndNonArrayValue, value.GetType().Name);
                }
            }
            finally
            {
                closure.RemoveCurrentClosure();
            }
        }

        private DereferencedPath UnwrapDereferenceChain(PropertyDereferenceExpression dereference, EvaluationContext context, bool isStatementPath = false)
        {
            var rangeVariable = EvaluateExpression(dereference.Variable, context) as RangeVariable;

            var currentProperty = rangeVariable?.Value;
            var currentName = rangeVariable?.Name ?? dereference.Variable.Name;

            // The variable itself is indexed or sliced first (e.g. "@x[0].name"), as with indexing it on its own.

            foreach (var indexer in dereference.VariableIndexers)
            {
                if (ValueResolutionExtensions.IsNull(currentProperty))
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.AttemptedToIndexOrSliceNullVariableValue, currentName);
                }

                currentProperty = IndexOrSliceToken(indexer, currentProperty!, context);
            }

            for (var i = 0; i < dereference.DereferenceChain.Length; i++)
            {
                var propertyReference = dereference.DereferenceChain[i];

                // Following C#, a null-safe dereference guards the value to its left: '@x?.first' gives null without looking for
                // 'first' when '@x' is null or missing, and skips the rest of the chain (including any piped methods) along with it.
                // A null-safe variable (e.g. '@x?.first') is the same as a null-safe dereference of its first property.

                var isNullSafe = propertyReference.IsNullSafe || (i == 0 && dereference.Variable.ProvidesNullSafeAccess == true);

                if (ValueResolutionExtensions.IsNull(currentProperty))
                {
                    if (isNullSafe)
                    {
                        var skippedDereferencePaths = dereference.DereferenceChain[i..].Select(x => x.PropertyName).ToArray();

                        return new DereferencedPath(rangeVariable, null, skippedDereferencePaths, isNullSafe: true);
                    }

                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.AttemptedToDereferenceMissingPath, propertyReference.PropertyName, currentName);
                }

                if (currentProperty is IJsonObject json)
                {
                    var node = json[propertyReference.PropertyName];

                    // Both JSON libraries give null for a property containing a JSON null, so it's only missing if the property isn't there.
                    // A statement's path still gets the containing object for it, so that '#setAt' can replace the null.

                    if (node is null && !isStatementPath && json.HasProperty(propertyReference.PropertyName))
                    {
                        node = context.CreateNullToken();
                    }

                    if (node is null)
                    {
                        var missingDereferencePaths = dereference.DereferenceChain[i..].Select(x => x.PropertyName).ToArray();

                        // A statement's path (e.g. in '#setAt') needs the deepest object that exists, so that it can add the rest of the path to it.

                        if (isStatementPath)
                        {
                            return new DereferencedPath(rangeVariable, json, missingDereferencePaths);
                        }

                        // A missing last property gives null, while one with more properties to dereference after it is an error (unless null-safe).
                        // An indexed one is always an error, as with indexing any other null value, which happens below.

                        if (i == dereference.DereferenceChain.Length - 1 && propertyReference.Indexers.Length == 0)
                        {
                            return new DereferencedPath(rangeVariable, null, missingDereferencePaths);
                        }
                    }

                    currentProperty = node;
                    currentName = propertyReference.PropertyName;

                    foreach (var indexer in propertyReference.Indexers)
                    {
                        currentProperty = IndexOrSliceProperty(propertyReference.PropertyName, indexer, currentProperty, context);
                    }
                }
                else if (currentProperty is IJsonValue)
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.EncounteredValueInDereferenceChainButExpectedObject, propertyReference.PropertyName);
                }
                else
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.EncounteredNonObjectInDereferenceChainButExpectedObject, propertyReference.PropertyName);
                }
            }

            return new DereferencedPath(rangeVariable, currentProperty);
        }

        /// <summary>
        /// Checks that an index or slice is within a string or array before using it, so that it can be reported as it was written (e.g. "^4").
        /// </summary>
        private void EnsureWithinBounds(RangeExpression range, string valueKind, int length, EvaluationContext context)
        {
            var (left, right) = EvaluateRangeIndexes(range, context);

            var start = range.StartIndex.IsOffsetFromEnd ? length - left : left;

            static string Describe(long index, bool isOffsetFromEnd) => isOffsetFromEnd ? $"^{index}" : index.ToString(CultureInfo.InvariantCulture);

            if (range.IsSingleIndex)
            {
                if (start < 0 || start >= length)
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToIndexOutsideOfBounds, Describe(left, range.StartIndex.IsOffsetFromEnd), valueKind, length);
                }

                return;
            }

            var end = range.EndIndex.IsOffsetFromEnd ? length - right : right;

            if (start < 0 || end > length || start > end)
            {
                // A range that runs to the end (e.g. "1..") ends at "^0", which isn't written.

                var endText = range.EndIndex.IsOffsetFromEnd && right == 0 ? string.Empty : Describe(right, range.EndIndex.IsOffsetFromEnd);

                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToSliceOutsideOfBounds, $"{Describe(left, range.StartIndex.IsOffsetFromEnd)}..{endText}", valueKind, length);
            }
        }

        private IJsonToken? IndexOrSliceProperty(string propertyName, RangeExpression indexer, IJsonToken? value, EvaluationContext context)
        {
            if (ValueResolutionExtensions.IsNull(value))
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.AttemptedToIndexOrSliceNullPropertyValue, propertyName);
            }

            return IndexOrSliceToken(indexer, value!, context);
        }

        private IJsonToken? IndexOrSliceToken(RangeExpression indexer, IJsonToken value, EvaluationContext context)
        {
            var result = IndexOrSliceWithRange(indexer, value, context, isRootExpression: false);

            return result as IJsonToken ?? context.JsonContext.JsonTokenReader.CreateTokenFrom(result);
        }

        private object UnwrapLiteralValue(LiteralExpression literal, EvaluationContext context)
        {
            if (literal.Type == typeof(string))
            {
                return literal.Value;
            }

            if (literal.Type == typeof(long))
            {
                if (!long.TryParse(literal.Value, out var numericValue))
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToConvertValueToInteger, literal.Value);
                }

                return numericValue;
            }

            if (literal.Type == typeof(double))
            {
                if (!double.TryParse(literal.Value, out var numericValue))
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToConvertValueToDecimal, literal.Value);
                }

                return numericValue;
            }

            if (literal.Type == typeof(bool))
            {
                if (!bool.TryParse(literal.Value, out var booleanValue))
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToConvertValueToBoolean, literal.Value);
                }

                return booleanValue;
            }

            if (literal.Type == typeof(object) && literal.Value is null)
            {
                return default;
            }

            throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToConvertToBestTypeForLiteralValue, literal.Value);
        }

        private object? ExecuteMethodCall(MethodCallExpression call, EvaluationContext context, bool isRootExpression)
        {
            if (call.Signature.IsUnsafe && !_options.AllowUnsafeEvaluations)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnsafeMethodCallNotAllowed, call.Signature.Name);
            }

            // Method calls in the arguments of a property name method are evaluated as property values (see below),
            // so these checks require only the property name method itself to be valid in a property name.

            if (context.Mode == EvaluationMode.PropertyName && !call.Signature.IsAllowedAsPropertyName)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseMethodWithinPropertyName, call.Signature.Alias);
            }

            // Statements are evaluated in property value mode, but where they may appear is decided by StatementRules.

            if (context.Mode == EvaluationMode.PropertyValue && !call.Signature.IsAllowedAsPropertyValue && !call.Signature.IsAllowedAsStatement)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseMethodWithinPropertyValue, call.Signature.Alias);
            }

            if (!context.Token.IsWithinMatchBlock && call.Signature.IsAllowedAsMatchCase)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseMatchCaseMethodOutsideOfMatchBlock, call.Signature.Alias);
            }

            if (isRootExpression && context.Mode == EvaluationMode.PropertyName && context.Token.IsWithinMatchBlock && !call.Signature.IsAllowedAsMatchCase)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseMethodWithinMatchBlock, call.Signature.Alias);
            }

            if (!context.Token.IsWithinStatementBlock && call.Signature.IsAllowedAsStatement)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseMethodOutsideOfStatementBlock, call.Signature.Alias);
            }

            // The arguments of a method call in a property name are values, so they're evaluated as property values.
            // Otherwise, a method call within them would be treated as though it determined the property itself. That
            // also applies to anything evaluated later on their behalf, such as lambda bodies or lazy arguments.

            var argumentContext = context.Mode == EvaluationMode.PropertyName
                ? new EvaluationContext(EvaluationMode.PropertyValue, context.Expression, context.JsonContext, context.Token, context.Scope, context.Transform)
                : context;

            var actualParameterValues = new List<object>();
            var variadicParameterValue = new List<object>();
            var isPatternMethod = call.Signature.IsSystemMethod && call.Signature.Alias == PatternMethodName;

            // We could have the last parameter prior to the EvaluationContext be variadic
            // so if that's the case then we need to start collecting those differently
            // when we reach that location. For external methods, though, it will be the
            // last parameter because the EvaluationContext is not allowed, so it needs to
            // understand that case as well.

            var numberOfFormalParameters = call.Signature.Parameters.Length;
            var hasEvaluationContext = numberOfFormalParameters > 0 && call.Signature.Parameters[^1].Type == typeof(EvaluationContext);
            var lastParameterIndexFromEnd = hasEvaluationContext && numberOfFormalParameters > 1 ? numberOfFormalParameters - 2 : numberOfFormalParameters - 1;
            var lastParameterIsVariadic = numberOfFormalParameters > 0 && call.Signature.Parameters[lastParameterIndexFromEnd].IsVariadic;
            var lastParameterIsOptional = numberOfFormalParameters > 0 && call.Signature.Parameters[lastParameterIndexFromEnd].IsOptional;

            for(var i = 0; i < call.ParameterValues.Length; i++)
            {
                var parameter = call.ParameterValues[i];
                var currentFormalParameter = (lastParameterIsVariadic && i >= lastParameterIndexFromEnd) ? call.Signature.Parameters[lastParameterIndexFromEnd] : call.Signature.Parameters[i];

                // A regex literal is given to a parameter that takes a pattern as the regex it describes, which was
                // built as it was parsed. It has no value of its own, so it can't be given to any other parameter.

                if (parameter is RegexLiteralExpression regexLiteral)
                {
                    if (!currentFormalParameter.AcceptsRegex)
                    {
                        throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter, regexLiteral.Text).WithSpan(regexLiteral.Span);
                    }

                    (currentFormalParameter.IsVariadic ? variadicParameterValue : actualParameterValues).Add(regexLiteral.Regex);

                    continue;
                }

                // An array or object literal given to #is is a pattern, where a regex literal can be an element or a
                // property's value. Anything else given to a method is evaluated as a value.

                var parameterContext = argumentContext.WithinPattern(isPatternMethod && (parameter is ArrayLiteralExpression || parameter is ObjectLiteralExpression));

                if (isPatternMethod)
                {
                    ThrowIfVariablePropertyOrIndex(parameter, context);
                }

                var isPipedValue = i == 0 && call.Pipe != PipeOperator.None && !currentFormalParameter.IsLazyEvaluated;

                // A piped value that is itself a method call is part of the same chain, so it can skip the rest of the chain.

                object? value;

                if (currentFormalParameter.IsLazyEvaluated)
                {
                    value = parameter;
                }
                else if (currentFormalParameter.Type == typeof(DereferencedPath) && parameter is PropertyDereferenceExpression statementPath)
                {
                    value = UnwrapDereferenceChain(statementPath, parameterContext, isStatementPath: true);
                }
                else if (isPipedValue && parameter is MethodCallExpression pipedCall)
                {
                    value = ExecutePipedMethodCall(pipedCall, parameterContext);
                }
                else
                {
                    value = EvaluateExpression(parameter, parameterContext);
                }

                value = value.UnwrapWith(context.JsonContext.JsonTokenReader);

                if (isPipedValue && (value is SkippedChain || IsSkippedByNullConditional(call, value, context)))
                {
                    return SkippedChain.Instance;
                }

                // External methods take the value that a path, variable or dereferenced property holds, rather than the
                // reference itself. A library method that takes the path as text (e.g. #valueOf) is given its text instead.

                if (!call.Signature.IsSystemMethod && value is RangeVariable variable)
                {
                    value = variable.Value?.ToTypeOf<object>();
                }
                else if (!call.Signature.IsSystemMethod && value is DereferencedPath path)
                {
                    value = UnwrapDereferencedPathForExternalMethod(path);
                }
                else if (!call.Signature.IsSystemMethod && value is QueryPathReference externalPath)
                {
                    value = context.SelectTokenAt(externalPath)?.ToTypeOf<object>();
                }
                else if (value is QueryPathReference textPath && currentFormalParameter.Type == typeof(string))
                {
                    value = textPath.Path;
                }

                if (value is IJsonArray array)
                {
                    if (currentFormalParameter.Type != typeof(IJsonArray) && currentFormalParameter.Type != typeof(object))
                    {
                        if (currentFormalParameter.Type.IsGenericType && currentFormalParameter.Type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                        {
                            var elementType = currentFormalParameter.Type.GetGenericArguments()[0];
                            value = array.Select(x => x.ToTypeOf(elementType)) switch
                            {
                                var x when elementType == typeof(string) => x.Cast<string>(),
                                var x when elementType == typeof(long) => x.Cast<long>(),
                                var x when elementType == typeof(double) => x.Cast<double>(),
                                var x when elementType == typeof(bool) => x.Cast<bool>(),
                                var x when elementType == typeof(IJsonToken) => x.Cast<IJsonToken>(),
                                var x when elementType == typeof(IJsonObject) => x.Cast<IJsonObject>(),
                                var x when elementType == typeof(IJsonArray) => x.Cast<IJsonArray>(),
                                _ => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToConvertToCurrentParameterEnumerableType, call.Signature, currentFormalParameter.Name)
                            };
                        }
                        else if (currentFormalParameter.Type.IsArray && currentFormalParameter.Type.IsArray)
                        {
                            var elementType = currentFormalParameter.Type.GetElementType();
                            value = array.Select(x => x.ToTypeOf(elementType)).ToArray();
                        }
                        else
                        {
                            throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToConvertJsonArrayToRequiredParameterType, call.Signature.Name, currentFormalParameter.Name);
                        }
                    }
                }
                else if (value is LambdaMethod lambda && currentFormalParameter.Type != typeof(LambdaMethod) && !currentFormalParameter.AcceptsLambda && !IsUntypedExternalParameter(call.Signature, currentFormalParameter))
                {
                    if (!currentFormalParameter.IsDelegate)
                    {
                        throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToUseLambdaAsArgumentForNonDelegateParameter, call.Signature.Name, currentFormalParameter.Name);
                    }

                    IJsonToken? ExecuteCustomLambda(object value)
                    {
                        try
                        {
                            var parameters = ((object[])value).Select(x => context.CreateTokenFrom(x)).ToArray();

                            for(var i = 0; i < parameters.Length && i < lambda.Variables.Length; i++)
                            {
                                var variable = new RangeVariable(lambda.Variables[i].Name, parameters[i]);

                                context.Scope.AddOrUpdateVariable(variable);
                            }

                            var evaluationContext = new EvaluationContext(
                                argumentContext.Mode,
                                lambda.Body,
                                context.JsonContext,
                                context.Token,
                                context.Scope,
                                context.Transform);

                            var result = Evaluate(evaluationContext);

                            return result.TransformedToken;
                        }
                        finally
                        {
                            context.Scope.RemoveCurrentVariablesLayer();
                        }
                    }

                    value = LambdaWrapperCache.BuildLambdaDelegate(call.Signature.Name, currentFormalParameter.Type, ExecuteCustomLambda);
                }
                else if (currentFormalParameter.IsDelegate)
                {
                    throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.DelegateParameterRequiresLambdaArgument, call.Signature.Name, currentFormalParameter.Name);
                }

                if (currentFormalParameter.IsVariadic)
                {
                    variadicParameterValue.Add(value);
                }
                else
                {
                    actualParameterValues.Add(value);
                }
            }

            if (lastParameterIsVariadic)
            {
                actualParameterValues.Add(variadicParameterValue.ToArray());
            }
            else if (lastParameterIsOptional && call.ParameterValues.Length < lastParameterIndexFromEnd + 1)
            {
                var optionalDefaultValue = call.Signature.Parameters[lastParameterIndexFromEnd].OptionalDefaultValue;

                actualParameterValues.Add(optionalDefaultValue);
            }

            if (call.Signature.IsSystemMethod)
            {
                actualParameterValues.Add(context);
            }

            if (context.Mode == EvaluationMode.PropertyName)
            {
                context.Token.ResolvedPropertyName = context.Expression switch
                {
                    MethodCallExpression method => method.GeneratedName,
                    _ => default
                };
            }

            if (call.Signature.Parameters.Length > actualParameterValues.Count)
            {
                var nextMissingParameter = call.Signature.Parameters[actualParameterValues.Count - 1];

                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.MissingRequiredMethodParameter, call.Signature.Name, nextMissingParameter.Name, nextMissingParameter.Type);
            }
            else if (actualParameterValues.Count > call.Signature.Parameters.Length && !lastParameterIsVariadic)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.MethodCallActualParameterCountExceedsFormalParameterCount, call.Signature.Name, call.Signature.Parameters.Length);
            }

            // A trace scope is kept on the context's message provider, which every transformation using the context shares, so
            // one is only opened when tracing is enabled. That keeps a transformer safe to use from several threads at once
            // otherwise, and avoids writing out each argument and result as text just to discard it.

            using var traceScope = !_options.IsExecutionTracingEnabled
                ? null
                : call.Signature.Name == nameof(TransformationMethods.Transform)
                    ? context.JsonContext.CreateExecutionTraceScope(actualParameterValues[1]?.ToString())
                    : context.JsonContext.CreateExecutionTraceScope();

            if (traceScope != null)
            {
                var parameterStrings = actualParameterValues.Select(v => v?.ToString() ?? "null").ToArray();
                var input = string.Join(",", parameterStrings);

                traceScope.WriteMethodInvocationCheckpoint($"Invoking method '{call.Signature.Name}'");
                traceScope.WriteInputCheckpoint($"Method input '{input}'", parameterStrings);
            }

            var resultValue = InvokeMethod(call.Signature, actualParameterValues, context);

            // An enumerable sequence of JSON tokens is possible to get back from a method call, such as the
            // result of looping over an object or array, and those tokens are orphans that need to be
            // collected and put into the appropriate structure before sending back to the caller.
            // We could also potentially get back a JSON object or array itself, which is already
            // contained and does not need to be packed up into a structure even though they can be enumerated
            // as a sequence of tokens, so we're disallowing the repackaging operation for those types here.

            var isResultJsonObjectOrArray = resultValue is IJsonObject || resultValue is IJsonArray;

            if (!isResultJsonObjectOrArray && typeof(IEnumerable<IJsonToken>).IsAssignableFrom(resultValue?.GetType()))
            {
                // We may have gotten a sequence of either array elements or object properties back
                // with that call so we need to iterate over them and populate the appropriate target structure.

                if (context.Token.CurrentTransformerToken.Type == JsonTokenType.Array)
                {
                    resultValue = context.JsonContext.JsonTokenReader.CreateArrayFrom((IEnumerable<IJsonToken>?)resultValue);
                }
                else if (context.Token.CurrentTransformerToken.Type == JsonTokenType.Object)
                {
                    resultValue = context.JsonContext.JsonTokenReader.CreateObjectFrom((IEnumerable<IJsonToken>?)resultValue);
                }
            }
            else if (!isResultJsonObjectOrArray && IsEnumerableAsPrimitiveType(resultValue, out var sequence))
            {
                var tokenSequence = sequence.Select(x => context.JsonContext.JsonTokenReader.CreateTokenFrom(x));

                resultValue = context.JsonContext.JsonTokenReader.CreateArrayFrom(tokenSequence);
            }
            
            if (traceScope != null)
            {
                var resultString = resultValue?.ToString();

                traceScope.WriteOutputCheckpoint($"Method invocation completed with '{resultString}'", resultString);
            }

            if (context.Mode == EvaluationMode.PropertyName)
            {
                // The method may have been a value generator, meaning that evaluating the property name will
                // also cause the value for that property to be generated (e.g. the loop method) but if we're
                // taking a look at a non-generator property then this needs to be flagged when it's sent back so that
                // the transformer follows up with evaluating the value as well and doesn't just assume that
                // it's already happened.

                if (call.Signature.IsValueGenerator)
                {
                    return new EvaluationResult(context.Token.PropertyName, context.Token.ResolvedPropertyName, (IJsonToken)resultValue, rangeVariable: context.Token.ParentRangeVariable ?? call.GeneratedVariable);
                }

                // We already know that we need to also evaluate the value in addition to the property,
                // but since we're on the property name side we need to figure out what the new name of this
                // property is going to be and send that back out with the result so it gets named appropriately.

                var resolvedPropertyName = resultValue switch
                {
                    IJsonProperty property => property.PropertyName,
                    IJsonValue value => value.ToTypeOf<string>(),
                    _ => throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToResolveNewPropertyNameForUnsupportedResultOfType, resultValue?.GetType())
                };

                return new EvaluationResult(context.Token.PropertyName, resolvedPropertyName, context.Token.CurrentTransformerToken, isValuePendingEvaluation: true);
            }
            else if (context.Mode == EvaluationMode.PropertyValue)
            {
                if (call is IndexOrSliceMethodResultExpression indexOrSlice)
                {
                    return IndexOrSliceWithRange(indexOrSlice.ResultRange, (IJsonToken)resultValue, context, isRootExpression);
                }

                return resultValue;
            }

            throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToApplyMethodResultsWithUnknownEvaluationMode, context.Mode);
        }

        private static bool IsEnumerableAsPrimitiveType(object? obj, out IEnumerable<object> result)
        {
            if (obj is null)
            {
                result = Array.Empty<object>();
                return false;
            }

            var type = obj.GetType();

            var isAssignable = typeof(IEnumerable<string>).IsAssignableFrom(type) ||
                               typeof(IEnumerable<long>).IsAssignableFrom(type) ||
                               typeof(IEnumerable<double>).IsAssignableFrom(type) ||
                               typeof(IEnumerable<bool>).IsAssignableFrom(type);
            
            if (!isAssignable)
            {
                result = Array.Empty<object>();
                return false;
            }

            result = ((IEnumerable)obj).OfType<object>();

            return true;
        }

        /// <summary>
        /// Determines whether an external method's parameter is untyped (an object, or a params array of them), which
        /// accepts a lambda as the <see cref="LambdaMethod"/> itself. This lets a method take any arguments, such as a
        /// stand-in for a method that isn't available, without knowing which of them are lambdas.
        /// </summary>
        private static bool IsUntypedExternalParameter(MethodSignature signature, MethodParameter parameter)
        {
            var type = parameter.IsVariadic && parameter.Type.IsArray ? parameter.Type.GetElementType() : parameter.Type;

            return !signature.IsSystemMethod && type == typeof(object);
        }

        /// <summary>
        /// Stands in for the result of a chain of piped method calls that a null-conditional operator ('?.' or '?->') cut short,
        /// so that the rest of the chain is skipped too. The chain as a whole then gives null (see <see cref="EndChain"/>).
        /// </summary>
        private sealed class SkippedChain
        {
            public static readonly SkippedChain Instance = new SkippedChain();
        }

        private static object? EndChain(object? result)
        {
            return result is SkippedChain ? default : result;
        }

        /// <summary>
        /// Gets whether a value piped into a method skips it (and the rest of its chain), which happens when a null-safe
        /// dereference skipped its chain (e.g. "@x?.name->#trim()" when '@x' is null) or a null-conditional pipe finds
        /// null or nothing (e.g. "@x.name?->#trim()" when 'name' is null or missing).
        /// </summary>
        private static bool IsSkippedByNullConditional(MethodCallExpression call, object? value, EvaluationContext context)
        {
            static bool IsNullOrMissing(DereferencedPath path) => path.MissingPaths.Length > 0 || ValueResolutionExtensions.IsNull(path.ObtainableToken);

            if (value is DereferencedPath { IsNullSafe: true })
            {
                return true;
            }

            if (call.Pipe != PipeOperator.NullConditionalPipe)
            {
                return false;
            }

            return value switch
            {
                null => true,
                IJsonToken token => ValueResolutionExtensions.IsNull(token),
                RangeVariable variable => ValueResolutionExtensions.IsNull(variable.Value),
                DereferencedPath path => IsNullOrMissing(path),
                QueryPathReference path => ValueResolutionExtensions.IsNull(context.SelectTokenAt(path)),
                _ => false
            };
        }

        private static object? UnwrapDereferencedPathForExternalMethod(DereferencedPath path)
        {
            // A missing property, or a chain skipped by a null-safe dereference, gives null.

            return path.MissingPaths.Length > 0 ? null : path.ObtainableToken?.ToTypeOf<object>();
        }

        private static object? InvokeMethod(MethodSignature method, IEnumerable<object?> actualParameterValues, EvaluationContext context)
        {
            try
            {
                if (method.CallType == CallType.Static)
                {
                    context.JsonContext.WriteInfoFor<ExpressionEvaluator>($"Attempting to invoke static method '{method.AssemblyQualifiedTypeName}.{method.Name}'");

                    var type = Type.GetType(method.AssemblyQualifiedTypeName);

                    return type
                        .ThrowIfNull(nameof(type), $"Unable to locate type '{method.AssemblyQualifiedTypeName}' for invocation of method '{method.Name}'")
                        .AndGet(x => x.GetMethod(method.Name, BindingFlags.Public | BindingFlags.Static))
                        .ThrowIfNull(nameof(method.Name), $"Unable to locate static method '{method.Name}' within type '{method.AssemblyQualifiedTypeName}'")
                        .AndFinally(x => x.Value!.Invoke(null, actualParameterValues.ToArray()));
                }
                else if (method.CallType == CallType.Instance)
                {
                    context.JsonContext.WriteInfoFor<ExpressionEvaluator>($"Attempting to invoke instance method '{method.Name}'");

                    if (context.JsonContext.MethodContext is null)
                    {
                        throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToInvokeInstanceMethodWithoutMethodContext, method.Name);
                    }

                    var methodInfo = context.JsonContext.MethodContext.GetType().GetMethod(method.Name, BindingFlags.Public | BindingFlags.Instance);

                    if (methodInfo is null)
                    {
                        throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToLocateInstanceMethodWithProvidedMethodContext, method.Name, context.JsonContext.MethodContext.GetType().FullName);
                    }

                    return methodInfo.Invoke(context.JsonContext.MethodContext, actualParameterValues.ToArray());
                }

                else if (method.CallType == CallType.Delegate && method.MethodDelegate != null)
                {
                    context.JsonContext.WriteInfoFor<ExpressionEvaluator>($"Attempting to invoke delegate method '{method.Name}'");

                    return method.MethodDelegate.DynamicInvoke(actualParameterValues.ToArray());
                }

                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToInvokeMethodWithUnknownCallType, method.CallType);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                // Reflection wraps whatever the method raised, which says nothing more, so the method's own error is kept.

                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.ExternalMethodInvocationCausedAnException, ex.InnerException, GetReportedName(method));
            }
            catch (Exception ex) when (!(ex is JoltException))
            {
                // Calling the method failed without it running (e.g. its arguments didn't match), which is reported the same way.

                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.ExternalMethodInvocationCausedAnException, ex, GetReportedName(method));
            }
        }

        /// <summary>
        /// Gets the name that a method is called by in a transformer (e.g. "foreach" rather than the .NET name
        /// "LoopOnArrayOrObjectAtPath"), qualified by its namespace when it has one (e.g. "acme.reverse"), or its .NET
        /// name when it has no alias.
        /// </summary>
        private static string GetReportedName(MethodSignature method)
        {
            return string.IsNullOrWhiteSpace(method.Alias) ? method.Name : method.QualifiedAlias;
        }
    }
}
