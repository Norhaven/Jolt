using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Parsing.Parsers
{
    internal sealed class ArrayLiteralExpressionParser : SpecializedExpressionParser
    {
        public override AtomType AtomType => AtomType.ArrayLiteral;

        public ArrayLiteralExpressionParser(ExpressionReader reader, IAtomExpressionParser atomParser) 
            : base(reader, atomParser)
        {
        }

        public override bool CanParse(IJsonContext context)
        {
            return IsInCategory(ExpressionTokenCategory.StartOfIndexerOrArrayLiteral);
        }

        public override bool TryParse(IJsonContext context, out Expression? expression)
        {
            expression = default;

            if (_reader.CurrentToken.Category != ExpressionTokenCategory.StartOfIndexerOrArrayLiteral)
            {
                return false;
            }

            _reader.ConsumeCurrent();

            var elements = new List<Expression>();

            var rangeVariableParser = GetExpressionParserOf<RangeVariableExpressionParser>();

            while (_reader.CurrentToken != null && _reader.CurrentToken.Category != ExpressionTokenCategory.EndOfIndexerOrArrayLiteral)
            {
                // A variable that starts the element may have a range after its "in" (e.g. "@rest in ..").

                rangeVariableParser.ArrayElementStart = _reader.ConsumedCount;

                if (!_atomParser.TryParse(context, out var element))
                {
                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToParseArrayLiteralElementAtPosition, _reader.Position);
                }

                elements.Add(ToSegmentIfPresent(context, element!));

                if (_reader.CurrentToken?.Category == ExpressionTokenCategory.ParameterSeparator)
                {
                    _reader.ConsumeCurrent();
                    continue;
                }

                // Anything else after an element (e.g. "[ 1, ) ]" or "[ 1 2 ]") would otherwise be read again without
                // being consumed, which never ends.

                if (_reader.CurrentToken != null && _reader.CurrentToken.Category != ExpressionTokenCategory.EndOfIndexerOrArrayLiteral)
                {
                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToParseArrayLiteralElementAtPosition, _reader.Position);
                }
            }

            _reader.ExpectAndConsume(ExpressionTokenCategory.EndOfIndexerOrArrayLiteral);

            expression = ParsePipedMethodCallsFrom(context, new ArrayLiteralExpression(elements));

            return true;
        }

        /// <summary>
        /// Reads an array pattern's segment when an element is followed by "in" and a range (e.g. "2 in ..^3" or "_ in .."),
        /// for an array that's a pattern in #is. A variable reads its own "in" and what follows it as the source of an
        /// enumeration (e.g. "@rest in .."), which is a segment that captures the run when the source is a range.
        /// </summary>
        private Expression ToSegmentIfPresent(IJsonContext context, Expression element)
        {
            if (element is EnumerateAsVariableExpression enumeration && enumeration.EnumerationSource is RangeExpression variableRange)
            {
                if (enumeration.Variable is RangeVariablePairExpression)
                {
                    throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.ExpectedRangeAfterInKeywordInArrayPattern, enumeration.Variable.Name);
                }

                return new ArrayPatternSegmentExpression(enumeration.Variable, variableRange)
                    .WithSpan(ExpressionSpan.Cover(enumeration.Variable.Span, variableRange.Extent ?? variableRange.Span));
            }

            if (_reader.IsCompleted || _reader.CurrentToken.Category != ExpressionTokenCategory.In)
            {
                return element;
            }

            _reader.ConsumeCurrent();

            var range = GetExpressionParserOf<RangeExpressionParser>().ParseSegmentRange(context);
            var end = _reader.LastConsumed?.Span;

            return new ArrayPatternSegmentExpression(element, range)
                .WithSpan(ExpressionSpan.Cover(element.Extent ?? element.Span, end));
        }
    }
}
