using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Jolt.Parsing.Parsers
{
    internal sealed class MethodCallExpressionParser : SpecializedExpressionParser
    {
        public override AtomType AtomType => AtomType.MethodCall;

        public MethodCallExpressionParser(ExpressionReader reader, IAtomExpressionParser atomParser)
            : base(reader, atomParser)
        {
        }

        public override bool CanParse(IJsonContext context)
        {
            return IsInCategory(ExpressionTokenCategory.StartOfMethodCall, ExpressionTokenCategory.StartOfPipedMethodCall, ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall);
        }

        public override bool TryParse(IJsonContext context, out Expression? expression)
        {
            expression = default;

            if (!TryParse(context, out var methodCallExpression, default))
            {
                return false;
            }

            expression = methodCallExpression;

            return true;
        }

        private Expression TryReduce(IJsonContext context, Expression expression)
        {   
            if (_reader.IsCategory(ExpressionTokenCategory.CloseParenthesesGroup))
            {
                return expression;
            }

            if (_reader.IsCategory(ExpressionTokenCategory.RangeExpressionOperator))
            {
                if (expression is LiteralExpression literal && literal.Type == typeof(long))
                {
                    if (_atomParser.TryParse(context, out var rangeExpression) && rangeExpression is RangeExpression range)
                    {
                        return new RangeExpression(new RangeIndexExpression(expression, false), range.EndIndex);
                    }

                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToReduceLiteralFollowedByRangeExpression, literal.Value);
                }
                else if (expression is RangeVariableExpression variable)
                {
                    if (_atomParser.TryParse(context, out var rangeExpression) && rangeExpression is RangeExpression range)
                    {
                        return new RangeExpression(new RangeIndexExpression(expression, false), range.EndIndex);
                    }

                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToReduceRangeVariableFollowedByRangeExpression, variable.Name);
                }
                else if (expression is MethodCallExpression methodCall)
                {
                    if (_atomParser.TryParse(context, out var rangeExpression) && rangeExpression is RangeExpression range)
                    {
                        return new RangeExpression(new RangeIndexExpression(expression, false), range.EndIndex);
                    }

                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToReduceMethodCallFollowedByRangeExpression, methodCall.Signature.Name);
                }
            }

            return expression;
        }

        /// <summary>
        /// Gets whether a token starts a piped method call, i.e. with either '->' or the null-conditional '?->'.
        /// </summary>
        public static bool IsStartOfPipe(ExpressionToken? token)
        {
            return token?.Category == ExpressionTokenCategory.StartOfPipedMethodCall || token?.Category == ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall;
        }

        public bool TryParse(IJsonContext context, out MethodCallExpression? methodCall, Expression? invocationSource)
        {
            methodCall = default;

            if (!_reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.StartOfMethodCall || IsStartOfPipe(x), out var methodStart))
            {
                return false;
            }

            var pipe = methodStart.Category switch
            {
                ExpressionTokenCategory.StartOfPipedMethodCall => PipeOperator.Pipe,
                ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall => PipeOperator.NullConditionalPipe,
                _ => PipeOperator.None
            };

            if (!_reader.TryConsumeNext(out var potentiallyQualifiedMethodName))
            {
                return false;
            }

            // The method is located by its name, including the leading "#" (e.g. "#valueOf"), but not a pipe's arrow, which
            // the start of a piped call also covers (e.g. "->#").
            var hashSpan = pipe != PipeOperator.None && methodStart.Span is ExpressionSpan start && start.Length > 0
                ? new ExpressionSpan(start.End - 1, 1)
                : methodStart.Span;
            var nameSpan = ExpressionSpan.Cover(hashSpan, potentiallyQualifiedMethodName.Span);

            if (!_reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.StartOfMethodParameters))
            {
                return false;
            }

            // If the method call was initiated off of a range variable, we need to include that as the first parameter
            // so it doesn't get lost in the shuffle and give us a parameter count mismatch.

            var actualParameters = invocationSource != null ? new List<Expression> { invocationSource } : new List<Expression>();

            // An unclosed method call (e.g. "#valueOf(" while it is being written) ends before its parameters do.

            if (_reader.IsCompleted)
            {
                throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.ExpectedTokenButFoundEndOfExpression, ExpressionTokenCategory.CloseParenthesesGroup.GetDescription());
            }

            if (_reader.CurrentToken.Category != ExpressionTokenCategory.CloseParenthesesGroup)
            {
                do
                {
                    if (!_atomParser.TryParse(context, out var actualValue))
                    {
                        return false;
                    }

                    actualValue = TryReduce(context, actualValue);

                    actualParameters.Add(actualValue);

                    if (_reader.IsCategory(ExpressionTokenCategory.CloseParenthesesGroup))
                    {
                        break;
                    }
                }
                while (_reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.ParameterSeparator));
            }

            if (!_reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.CloseParenthesesGroup))
            {
                return false;
            }

            MethodSignature? methodSignature;

            try
            {
                methodSignature = context.ReferenceResolver.GetMethod(potentiallyQualifiedMethodName.Value);
            }
            catch (JoltException ex) when (ex.Span is null)
            {
                // The name alone may not say which method to call (e.g. one in each of two namespaces), which is located at the name.
                ex.WithSpan(nameSpan);
                throw;
            }

            if (methodSignature is null)
            {
                throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToFindMethodImplementation, potentiallyQualifiedMethodName.Value).WithSpan(nameSpan);
            }

            // A generated name or variable only follows the "into" keyword (e.g. "#foreach(@x in $.a) into 'name'").
            var isInto = _reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.Into);

            if (isInto && _reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.GeneratedNameIdentifier, out var generatedName))
            {
                methodCall = new MethodCallExpression(methodSignature, actualParameters.ToArray(), generatedName.Value, pipe: pipe).WithSpan(nameSpan);
                methodCall.Extent = GetOwnExtent(methodStart);
            }
            else if (isInto && _reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.RangeVariable, out var rangeVariable))
            {
                methodCall = new MethodCallExpression(methodSignature, actualParameters.ToArray(), rangeVariable.Value, new RangeVariable(rangeVariable.Value), pipe).WithSpan(nameSpan);
                methodCall.Extent = GetOwnExtent(methodStart);
            }
            else if (_reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.StartOfIndexerOrArrayLiteral, out var indexer))
            {                
                var rangeExpressionParser = _atomParser.GetExpressionParserOf<RangeExpressionParser>();

                if (!rangeExpressionParser.TryParse(context, out var range))
                {
                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.ExpectedIndexOrSliceRangeButFoundOtherExpression, _reader.CurrentToken.Value);
                }

                if (!_reader.TryMatchNextAndConsume(x => x.Category == ExpressionTokenCategory.EndOfIndexerOrArrayLiteral))
                {
                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToCloseIndexerExpressionAtPosition, _reader.Position);
                }

                methodCall = new MethodCallExpression(methodSignature, actualParameters.ToArray(), pipe: pipe).WithSpan(nameSpan);
                methodCall = new IndexOrSliceMethodResultExpression((RangeExpression)range, methodCall);
                methodCall.Extent = GetOwnExtent(methodStart);

                if (IsStartOfPipe(_reader.CurrentToken))
                {
                    if (!TryParse(context, out var pipedMethodCall, methodCall))
                    {
                        throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToCompleteParsingOfPipedMethodCall);
                    }

                    methodCall = pipedMethodCall;

                    return true;
                }
            }
            else if (IsStartOfPipe(_reader.CurrentToken))
            {
                var ownExtent = GetOwnExtent(methodStart);

                if (!TryParse(context, out var pipedMethodCall))
                {
                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToCompleteParsingOfPipedMethodCall);
                }

                // We're piping the initial method call results into the first argument of the target method,
                // so we need to switch the evaluation order around a little bit.

                methodCall = new MethodCallExpression(methodSignature, actualParameters.ToArray(), pipe: pipe).WithSpan(nameSpan);
                methodCall.Extent = ownExtent;

                var leftMostMethodCall = (MethodCallExpression)pipedMethodCall;
                MethodCallExpression? previousCall = default;

                while (leftMostMethodCall.ParameterValues.Length > 0)
                {
                    if (!(leftMostMethodCall.ParameterValues[0] is MethodCallExpression next))
                    {
                        break;
                    }

                    previousCall = leftMostMethodCall;
                    leftMostMethodCall = next;
                }

                var updatedParameters = new[] { methodCall }.Concat(leftMostMethodCall.ParameterValues);

                var updatedCall = leftMostMethodCall.WithParameters(updatedParameters);

                if (previousCall is null)
                {
                    methodCall = updatedCall;
                }
                else
                {
                    previousCall.ParameterValues[0] = updatedCall;
                    methodCall = (MethodCallExpression)pipedMethodCall;
                }
            }
            else
            {
                methodCall = new MethodCallExpression(methodSignature, actualParameters.ToArray(), pipe: pipe).WithSpan(nameSpan);
                methodCall.Extent = GetOwnExtent(methodStart);
            }

            return true;
        }

        /// <summary>
        /// Gets the text of a method call on its own, from its "#" (or a pipe's arrow) to the last token read for it,
        /// such as its closing parenthesis or generated name. A piped call's extent then grows to cover what's piped into it.
        /// </summary>
        private ExpressionSpan? GetOwnExtent(ExpressionToken methodStart)
        {
            if (!(methodStart.Span is ExpressionSpan start) || !(_reader.LastConsumed?.Span is ExpressionSpan last))
            {
                return default;
            }

            // A generated name's span leaves out its quotes (e.g. the "out" of "into 'out'"), so the closing one is added.

            var end = _reader.LastConsumed.Category == ExpressionTokenCategory.GeneratedNameIdentifier ? last.End + 1 : last.End;

            return end >= start.Start ? ExpressionSpan.FromBounds(start.Start, end) : default;
        }

        /// <summary>
        /// Makes the extent of each method call in a chain of pipes cover the calls piped into it, so that each covers the
        /// chain up to and including itself (e.g. "#valueOf($.a)->#trim()" for the "#trim" of "#valueOf($.a)->#trim()->#length()").
        /// </summary>
        internal static ExpressionSpan? CoverPipedValues(Expression expression)
        {
            if (expression is MethodCallExpression call && call.Pipe != PipeOperator.None && call.ParameterValues.Length > 0)
            {
                call.Extent = ExpressionSpan.Cover(CoverPipedValues(call.ParameterValues[0]), call.Extent);
            }

            return expression.Extent ?? expression.Span;
        }
    }
}
