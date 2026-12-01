using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Parsing.Parsers
{
    internal sealed class RangeExpressionParser : SpecializedExpressionParser
    {
        public override AtomType AtomType => AtomType.RangeExpression;

        public RangeExpressionParser(ExpressionReader reader, IAtomExpressionParser atomParser) 
            : base(reader, atomParser)
        {
        }

        public override bool CanParse(IJsonContext context) => IsInCategory(ExpressionTokenCategory.RangeExpressionOperator, ExpressionTokenCategory.RangeEndIndexer);

        public override bool TryParse(IJsonContext context, out Expression? expression)
        {
            var isRangeFromStart = IsInCategory(ExpressionTokenCategory.RangeExpressionOperator);

            var startIndex = isRangeFromStart ? new RangeIndexExpression(new LiteralExpression(typeof(long), "0"), false) : ParseIndexExpression(context);
            
            if (!IsInCategory(ExpressionTokenCategory.RangeExpressionOperator))
            {   
                expression = new RangeExpression(startIndex, startIndex);

                return true;
            }

            _reader.ConsumeCurrent();

            var isRangeToEnd = IsInCategory(ExpressionTokenCategory.EndOfIndexerOrArrayLiteral, ExpressionTokenCategory.ParameterSeparator, ExpressionTokenCategory.CloseParenthesesGroup);

            var endIndex = isRangeToEnd ? new RangeIndexExpression(new LiteralExpression(typeof(long), "0"), true) : ParseIndexExpression(context);
            
            expression = new RangeExpression(startIndex, endIndex) { IsStartOmitted = isRangeFromStart, IsEndOmitted = isRangeToEnd };

            return true;
        }

        /// <summary>
        /// Completes a range whose start has already been read as an expression of its own (e.g. the "3" of "3..5", which
        /// is read before it's known to start a range), when a ".." follows it. Otherwise, nothing is read. When the end
        /// isn't to be read, only whether a ".." follows is given.
        /// </summary>
        internal bool TryParseRangeFrom(IJsonContext context, Expression start, out RangeExpression? range, bool readEnd = true)
        {
            range = default;

            if (_reader.IsCompleted || _reader.CurrentToken.Category != ExpressionTokenCategory.RangeExpressionOperator)
            {
                return false;
            }

            if (!readEnd)
            {
                return true;
            }

            _reader.ConsumeCurrent();

            var isRangeToEnd = _reader.IsCompleted || IsInCategory(ExpressionTokenCategory.EndOfIndexerOrArrayLiteral, ExpressionTokenCategory.ParameterSeparator, ExpressionTokenCategory.CloseParenthesesGroup);
            var endIndex = isRangeToEnd ? new RangeIndexExpression(new LiteralExpression(typeof(long), "0"), true) : ParseIndexExpression(context);

            range = new RangeExpression(new RangeIndexExpression(start, false), endIndex) { IsEndOmitted = isRangeToEnd };

            return true;
        }

        /// <summary>
        /// Parses a range that's written after the "in" of an array pattern's segment (e.g. "..", "..^3", "1..4" or "^2.."),
        /// which must have its "..".
        /// </summary>
        internal RangeExpression ParseSegmentRange(IJsonContext context)
        {
            if (!_reader.IsCompleted && IsInCategory(ExpressionTokenCategory.RangeExpressionOperator, ExpressionTokenCategory.RangeEndIndexer))
            {
                if (TryParse(context, out var startingRange) && startingRange is RangeExpression range && !range.IsSingleIndex)
                {
                    return range;
                }
            }
            else if (!_reader.IsCompleted && _atomParser.TryParse(context, out var start) && start != null && TryParseRangeFrom(context, start, out var range) && range != null)
            {
                return range;
            }

            throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.ExpectedRangeAfterInKeywordInArrayPattern, _reader.IsCompleted ? string.Empty : _reader.CurrentToken.Value);
        }

        private RangeIndexExpression ParseIndexExpression(IJsonContext context)
        {
            var isOffsetFromEnd = _reader.CurrentToken?.Category == ExpressionTokenCategory.RangeEndIndexer;

            if (isOffsetFromEnd)
            {
                _reader.ConsumeCurrent();
            }

            if (!_atomParser.TryParse(context, out var indexExpression))
            {
                throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToParseRangeIndexExpressionAtPosition, _reader.Position);
            }

            return new RangeIndexExpression(indexExpression, isOffsetFromEnd);
        }
    }
}
