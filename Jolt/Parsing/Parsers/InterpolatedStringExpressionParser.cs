using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using System;
using System.Collections.Generic;

namespace Jolt.Parsing.Parsers
{
    /// <summary>
    /// Parses a string literal with expressions interpolated in it (e.g. 'Hello {@x.name}!'), which the token reader has
    /// read as its start, its pieces of text, the tokens of each expression between "{" and "}", and its end.
    /// </summary>
    internal sealed class InterpolatedStringExpressionParser : SpecializedExpressionParser
    {
        public override AtomType AtomType => AtomType.InterpolatedString;

        public InterpolatedStringExpressionParser(ExpressionReader reader, IAtomExpressionParser atomParser)
            : base(reader, atomParser)
        {
        }

        public override bool CanParse(IJsonContext context) => IsInCategory(ExpressionTokenCategory.StartOfInterpolatedString);

        public override bool TryParse(IJsonContext context, out Expression? expression)
        {
            expression = default;

            if (_reader.IsCompleted || _reader.CurrentToken.Category != ExpressionTokenCategory.StartOfInterpolatedString)
            {
                return false;
            }

            var start = _reader.ConsumeCurrent();
            var parts = new List<Expression>();

            while (!_reader.IsCompleted && _reader.CurrentToken.Category != ExpressionTokenCategory.EndOfInterpolatedString)
            {
                var token = _reader.ConsumeCurrent();

                if (token.Category == ExpressionTokenCategory.InterpolatedStringText)
                {
                    parts.Add(new LiteralExpression(typeof(string), token.Value).WithSpan(token.Span));

                    continue;
                }

                // The token reader gives nothing else between the pieces of text, other than the end of the string.

                parts.Add(ParseInterpolation(context, token));
            }

            var end = _reader.IsCompleted ? default : _reader.CurrentToken;

            _reader.ExpectAndConsume(ExpressionTokenCategory.EndOfInterpolatedString);

            var interpolated = new InterpolatedStringExpression(parts).WithSpan(ExpressionSpan.Cover(start.Span, end?.Span));

            expression = ParsePipedMethodCallsFrom(context, interpolated);

            return true;
        }

        /// <summary>
        /// Parses the expression between the "{" that has just been read and its "}", which must be a single expression.
        /// </summary>
        private Expression ParseInterpolation(IJsonContext context, ExpressionToken openingBrace)
        {
            var isEmpty = !_reader.IsCompleted && _reader.CurrentToken.Category == ExpressionTokenCategory.EndOfInterpolation;

            if (isEmpty || !_atomParser.TryParse(context, out var part) || part is null)
            {
                throw UnexpectedToken(context, openingBrace);
            }

            if (_reader.IsCompleted || _reader.CurrentToken.Category != ExpressionTokenCategory.EndOfInterpolation)
            {
                throw UnexpectedToken(context, openingBrace);
            }

            _reader.ConsumeCurrent();

            return part;
        }

        private Exception UnexpectedToken(IJsonContext context, ExpressionToken openingBrace)
        {
            var unexpected = _reader.IsCompleted ? default : _reader.CurrentToken;

            return context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.ExpectedExpressionWithinInterpolationInStringLiteral, unexpected?.Value ?? string.Empty)
                .WithSpan(unexpected?.Span ?? openingBrace.Span);
        }
    }
}
