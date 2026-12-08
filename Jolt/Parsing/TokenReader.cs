using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Parsing.Readers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Jolt.Parsing
{
    public sealed class TokenReader : BasicTokenReader, ITokenReader
    {
        public TokenReader(IMessageProvider messageProvider)
            : base(messageProvider)
        {
        }

        public bool StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(string expression)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                return false;
            }

            var stream = new TokenStream<char>(expression);

            if (stream.IsCompleted)
            {
                return false;
            }

            while (stream.CurrentToken == ExpressionToken.Whitespace)
            {
                stream.ConsumeCurrent();
            }

            return stream.CurrentToken == ExpressionToken.Hash ||
                   stream.CurrentToken == ExpressionToken.OpenParentheses ||
                   stream.CurrentToken == ExpressionToken.At ||
                   stream.CurrentToken == ExpressionToken.OpenSquareBracket ||
                   stream.CurrentToken == ExpressionToken.OpenCurlyBrace ||
                   stream.CurrentToken == ExpressionToken.Not;
        }

        public IEnumerable<ExpressionToken> ReadToEnd(string expression, EvaluationMode mode)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                yield break;
            }

            var stream = new TokenStream<char>(expression);
            var previousEnd = 0;

            while (!stream.IsCompleted)
            {
                foreach(var token in ReadTokenFrom(stream, mode))
                {
                    // Tokens are read lazily, so when one is produced, the stream has consumed exactly up to its end.
                    var end = Math.Max(previousEnd, Math.Min(stream.ConsumedCount, expression.Length));

                    // Tokens that include characters their value doesn't (e.g. the "->" of a pipe) are given their span as they're read.
                    token.Span ??= IncludeQuotes(expression, token, GetTokenSpan(expression, token, previousEnd, end));
                    previousEnd = end;

                    yield return token;
                }
            }
        }

        /// <summary>
        /// Reads a null-conditional piped method call (e.g. "?->#trim(") once its question mark has been consumed.
        /// </summary>
        private IEnumerable<ExpressionToken> ReadNullConditionalPipedMethodCallStart(ITokenStream<char> stream)
        {
            var arrowStart = OffsetOf(stream) - 1;

            if (stream.CurrentToken == ExpressionToken.ArrowBody)
            {
                stream.ConsumeCurrent();
            }

            if (stream.CurrentToken != ExpressionToken.ArrowHead)
            {
                throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedPipedMethodCallAfterArrowOperatorButFoundDifferentToken, stream.CurrentToken);
            }

            stream.ConsumeCurrent();

            return ReadPipedMethodCallStart(stream, arrowStart, isNullConditional: true);
        }

        /// <summary>
        /// Reads the start of a piped method call (e.g. "#trim(") once its arrow operator, which starts at the given offset,
        /// has been consumed. The first token covers the arrow along with the "#" (e.g. "->#" or "?->#").
        /// </summary>
        private IEnumerable<ExpressionToken> ReadPipedMethodCallStart(ITokenStream<char> stream, int? arrowStart, bool isNullConditional = false)
        {
            while (stream.CurrentToken == ExpressionToken.Whitespace)
            {
                stream.ConsumeCurrent();
            }

            // This should be a piped method call (if on the value side) or else that's a problem.

            if (stream.CurrentToken != ExpressionToken.Hash)
            {
                throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedPipedMethodCallAfterArrowOperatorButFoundDifferentToken, stream.CurrentToken);
            }

            yield return WithSpanFrom(arrowStart, stream, TokenFromCurrent(stream, isNullConditional ? ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall : ExpressionTokenCategory.StartOfPipedMethodCall));
            yield return TokenUntilMatchedWith(stream, ExpressionTokenCategory.Identifier, ExpressionToken.OpenParentheses);
            yield return TokenFromCurrent(stream, ExpressionTokenCategory.StartOfMethodParameters);
        }

        /// <summary>
        /// Gets the number of characters consumed so far, which is the offset of the current one, when the stream keeps count.
        /// </summary>
        private static int? OffsetOf(ITokenStream<char> stream) => (stream as TokenStream<char>)?.ConsumedCount;

        /// <summary>
        /// Gives a token the span from the given offset to what has been consumed, for a token that includes characters its
        /// value doesn't (e.g. the "." of a property dereference), whose span couldn't be found from its value once it's read.
        /// </summary>
        private static ExpressionToken WithSpanFrom(int? start, ITokenStream<char> stream, ExpressionToken token)
        {
            if (start is int from && OffsetOf(stream) is int end)
            {
                token.Span = ExpressionSpan.FromBounds(from, end);
            }

            return token;
        }

        /// <summary>
        /// Reads a JSON path, which is passed on to the JSON library without being interpreted here. Anything within square brackets
        /// is part of the path (e.g. "$['a b']" or "$.a[?(@.b > 1)]"). Outside of them, the path ends at whatever can follow a value.
        /// A hyphen can be part of a name, but ends the path at the arrow operator of a piped method call, which is consumed as well.
        /// </summary>
        private static ExpressionToken TokenForPath(ITokenStream<char> stream, out bool isPiped)
        {
            const char DoubleQuote = '"';
            const char Backslash = '\\';

            var path = new StringBuilder();
            var nesting = 0;
            var quote = default(char?);

            isPiped = false;

            while (!stream.IsCompleted)
            {
                var current = stream.CurrentToken;

                if (quote != null)
                {
                    path.Append(stream.ConsumeCurrent());

                    if (current == Backslash && !stream.IsCompleted)
                    {
                        path.Append(stream.ConsumeCurrent());
                    }
                    else if (current == quote)
                    {
                        quote = default;
                    }

                    continue;
                }

                if (nesting == 0)
                {
                    if (EndsPath(current, path))
                    {
                        break;
                    }

                    if (current == ExpressionToken.ArrowBody)
                    {
                        stream.ConsumeCurrent();

                        if (stream.CurrentToken == ExpressionToken.ArrowHead && !stream.IsCompleted)
                        {
                            stream.ConsumeCurrent();
                            isPiped = true;

                            break;
                        }

                        path.Append(ExpressionToken.ArrowBody);

                        continue;
                    }
                }
                else if (current == ExpressionToken.SingleQuote || current == DoubleQuote)
                {
                    quote = current;
                }
                else if (current == ExpressionToken.OpenParentheses)
                {
                    nesting++;
                }
                else if (current == ExpressionToken.CloseParentheses || current == ExpressionToken.CloseSquareBracket)
                {
                    nesting--;
                }

                if (current == ExpressionToken.OpenSquareBracket)
                {
                    nesting++;
                }

                path.Append(stream.ConsumeCurrent());
            }

            return new ExpressionToken(path.ToString(), ExpressionTokenCategory.PathLiteral);
        }

        private static bool EndsPath(char current, StringBuilder path)
        {
            switch (current)
            {
                case ExpressionToken.Comma:
                case ExpressionToken.CloseParentheses:
                case ExpressionToken.CloseSquareBracket:
                case ExpressionToken.CloseCurlyBrace:
                case ExpressionToken.Plus:
                case ExpressionToken.ForwardSlash:
                case ExpressionToken.Percent:
                case ExpressionToken.Equal:
                case ExpressionToken.Not:
                case ExpressionToken.LessThan:
                case ExpressionToken.GreaterThan:
                case ExpressionToken.QuestionMark:
                case ExpressionToken.And:
                case ExpressionToken.Or:
                    return true;

                // A star right after a dot is a wildcard (e.g. "$.*"), and anywhere else it's a multiplication.

                case ExpressionToken.Star:
                    return path[path.Length - 1] != ExpressionToken.Dot;

                default:
                    return char.IsWhiteSpace(current);
            }
        }

        /// <summary>
        /// Reads a variable, which is a single "@" followed by a name that follows the same rules as a C# identifier. The variable
        /// ends at the first character that can't be part of its name, which is then read as a token of its own (e.g. the "+" in "@a+1").
        /// </summary>
        private ExpressionToken TokenForVariable(ITokenStream<char> stream)
        {
            stream.ConsumeCurrent();

            if (stream.IsCompleted || !IsVariableNameStart(stream.CurrentToken))
            {
                throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.UnableToParseVariableName, stream.IsCompleted ? string.Empty : stream.CurrentToken.ToString());
            }

            var name = TokenUntilNotMatchedWith(stream, ExpressionTokenCategory.RangeVariable, IsVariableNamePart);

            return new ExpressionToken(ExpressionToken.At + name.Value, ExpressionTokenCategory.RangeVariable);
        }

        private static bool IsVariableNameStart(char character)
        {
            return character == '_' || char.GetUnicodeCategory(character) switch
            {
                UnicodeCategory.UppercaseLetter => true,
                UnicodeCategory.LowercaseLetter => true,
                UnicodeCategory.TitlecaseLetter => true,
                UnicodeCategory.ModifierLetter => true,
                UnicodeCategory.OtherLetter => true,
                UnicodeCategory.LetterNumber => true,
                _ => false
            };
        }

        private static bool IsVariableNamePart(char character)
        {
            return IsVariableNameStart(character) || char.GetUnicodeCategory(character) switch
            {
                UnicodeCategory.DecimalDigitNumber => true,
                UnicodeCategory.ConnectorPunctuation => true,
                UnicodeCategory.NonSpacingMark => true,
                UnicodeCategory.SpacingCombiningMark => true,
                UnicodeCategory.Format => true,
                _ => false
            };
        }

        /// <summary>
        /// Reads any indexes or slices of a variable or dereferenced property (e.g. the "[0]" in "@x.items[0].name", or "[1][0]" in
        /// "@x.rows[1][0]"), after which the chain of properties can carry on.
        /// </summary>
        private IEnumerable<ExpressionToken> ReadPropertyIndexerIfPresent(ITokenStream<char> stream, EvaluationMode mode)
        {
            while (stream.CurrentToken == ExpressionToken.OpenSquareBracket)
            {
                foreach (var token in ReadTokenFrom(stream, mode))
                {
                    yield return token;
                }
            }
        }

        /// <summary>
        /// The characters that end a dereferenced property name, which are whatever can follow a value.
        /// </summary>
        private static readonly char[] _propertyNameTerminators =
        {
            ExpressionToken.Whitespace,
            ExpressionToken.Dot,
            ExpressionToken.QuestionMark,
            ExpressionToken.Comma,
            ExpressionToken.Colon,
            ExpressionToken.CloseParentheses,
            ExpressionToken.OpenSquareBracket,
            ExpressionToken.CloseSquareBracket,
            ExpressionToken.CloseCurlyBrace,
            ExpressionToken.Plus,
            ExpressionToken.Star,
            ExpressionToken.ForwardSlash,
            ExpressionToken.Percent,
            ExpressionToken.Equal,
            ExpressionToken.Not,
            ExpressionToken.LessThan,
            ExpressionToken.GreaterThan,
            ExpressionToken.And,
            ExpressionToken.Or,
            ExpressionToken.Minus
        };

        /// <summary>
        /// Reads a dereferenced property name, which ends at an operator or anything else that can follow a value (e.g. the "+" in
        /// "@x.price+1" or the "-" in "@x.price-1"). A "-" that starts the arrow operator of a piped method call (e.g. "@x.name->#trim()")
        /// is left to be read along with the rest of the pipe.
        /// </summary>
        private ExpressionToken TokenForPropertyName(ITokenStream<char> stream, ExpressionTokenCategory category)
        {
            return TokenUntilMatchedWith(stream, category, _propertyNameTerminators);
        }

        /// <summary>
        /// Reads the name of a quoted value (e.g. into 'name') once its opening quote, at the given offset, has been
        /// consumed, along with its closing quote. A quote is written in it as two quotes (e.g. 'it''s'), and a backslash
        /// is text like any other character. The token's span covers the name as it's written, without its quotes.
        /// </summary>
        private ExpressionToken TokenForQuotedText(ITokenStream<char> stream, ExpressionTokenCategory category, int? openingQuote)
        {
            var text = new StringBuilder();

            while (true)
            {
                if (stream.IsCompleted)
                {
                    ConsumeClosingQuote(stream);
                }

                var current = stream.ConsumeCurrent();

                if (current == ExpressionToken.SingleQuote && !TryConsumeSecond(stream, ExpressionToken.SingleQuote))
                {
                    break;
                }

                text.Append(current);
            }

            var token = new ExpressionToken(text.ToString(), category);

            if (openingQuote is int start && OffsetOf(stream) is int end)
            {
                token.Span = ExpressionSpan.FromBounds(start + 1, end - 1);
            }

            return token;
        }

        /// <summary>
        /// The flags that can follow a regex literal's closing "/" (e.g. the "i" of "/abc/i").
        /// </summary>
        internal const string RegexLiteralFlags = "imsxn";

        /// <summary>
        /// Checks whether the "/" at the current position starts a regex literal rather than being a division operator.
        /// A regex literal is the argument of a method, or an element or property value of a pattern in #is, so it's one
        /// straight after a "(", ",", "[" or ":", where a division operator could never be, since there's no value before
        /// it to divide. Where a regex literal can't be used (e.g. as an index, "@x[/a/]") is reported once it's parsed.
        /// </summary>
        private static bool IsWhereRegexLiteralStarts(ITokenStream<char> stream)
        {
            var previous = (stream as TokenStream<char>)?.LastNonWhitespaceConsumed;

            return previous == ExpressionToken.OpenParentheses
                || previous == ExpressionToken.Comma
                || previous == ExpressionToken.OpenSquareBracket
                || previous == ExpressionToken.Colon;
        }

        /// <summary>
        /// Reads a regex literal (e.g. "/^\d{3}$/i") from its opening "/", up to its closing "/" and any flags after it.
        /// The pattern is everything between them, as it's written: a backslash escapes the character after it, so a
        /// "/" in the pattern is written as "\/", which .NET reads as a "/", and a "/" within a character class (e.g.
        /// "[/]") is part of it too. Neither a quote nor a brace means anything else, so neither is written twice. The
        /// token's value is the literal as it's written, which the parser splits into its pattern and flags.
        /// </summary>
        private ExpressionToken TokenForRegexLiteral(ITokenStream<char> stream)
        {
            const char Backslash = '\\';

            var start = OffsetOf(stream);
            var text = new StringBuilder();

            text.Append(stream.ConsumeCurrent());

            // Where the character class that the pattern is within starts in the text, if it's within one. A "]" straight
            // after its "[" or "[^" is part of the class, as .NET reads it (e.g. "[]a]"), rather than ending it.
            var classStart = default(int?);

            while (true)
            {
                if (stream.IsCompleted)
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedForwardSlashToEndRegexLiteralButFoundEndOfExpression, text.ToString())
                        .WithSpan(start is int from && OffsetOf(stream) is int to ? ExpressionSpan.FromBounds(from, to) : default(ExpressionSpan?));
                }

                var current = stream.ConsumeCurrent();

                text.Append(current);

                if (current == Backslash)
                {
                    if (!stream.IsCompleted)
                    {
                        text.Append(stream.ConsumeCurrent());
                    }
                }
                else if (classStart is int openingBracket)
                {
                    var isFirstInClass = text.Length - 1 == openingBracket + 1 || (text.Length - 1 == openingBracket + 2 && text[openingBracket + 1] == ExpressionToken.Caret);

                    if (current == ExpressionToken.CloseSquareBracket && !isFirstInClass)
                    {
                        classStart = default;
                    }
                }
                else if (current == ExpressionToken.OpenSquareBracket)
                {
                    classStart = text.Length - 1;
                }
                else if (current == ExpressionToken.ForwardSlash)
                {
                    break;
                }
            }

            var literal = text.ToString();

            while (!stream.IsCompleted && char.IsLetterOrDigit(stream.CurrentToken))
            {
                var flagStart = OffsetOf(stream);
                var flag = stream.ConsumeCurrent();

                if (RegexLiteralFlags.IndexOf(flag) < 0 || text.ToString(literal.Length, text.Length - literal.Length).IndexOf(flag) >= 0)
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.UnableToUseFlagInRegexLiteral, flag, text.ToString() + flag)
                        .WithSpan(flagStart is int at ? new ExpressionSpan(at, 1) : default(ExpressionSpan?));
                }

                text.Append(flag);
            }

            return WithSpanFrom(start, stream, new ExpressionToken(text.ToString(), ExpressionTokenCategory.RegexLiteral));
        }

        /// <summary>
        /// Reads a string literal from its opening quote. A literal without a "{" that starts an interpolated expression
        /// is a single token. One with them (e.g. 'Hello {@x.name}!') is read as its start, each piece of its text, the
        /// tokens of each expression between "{" and "}", and its end, so that every token keeps its place in the
        /// expression. An expression may contain anything another can, including string literals and object literals of
        /// its own, since those are read as tokens, so their quotes and braces don't end it.
        /// </summary>
        private IEnumerable<ExpressionToken> ReadStringLiteral(ITokenStream<char> stream, EvaluationMode mode)
        {
            var openingQuote = OffsetOf(stream);

            stream.ConsumeCurrent();

            var textStart = OffsetOf(stream);
            var text = ReadStringLiteralText(stream, out var textEnd, out var stop);

            if (stop != StringLiteralStop.OpeningBrace)
            {
                var token = new ExpressionToken(text, ExpressionTokenCategory.StringLiteral);

                if (openingQuote is int start && OffsetOf(stream) is int end)
                {
                    token.Span = ExpressionSpan.FromBounds(start, end);
                }

                yield return token;

                EndStringLiteral(stream, text, stop);

                yield break;
            }

            var startOfString = TokenFrom(ExpressionToken.SingleQuote.ToString(), ExpressionTokenCategory.StartOfInterpolatedString);

            if (openingQuote is int quote)
            {
                startOfString.Span = new ExpressionSpan(quote, 1);
            }

            yield return startOfString;

            while (true)
            {
                if (text.Length > 0)
                {
                    var textToken = TokenFrom(text, ExpressionTokenCategory.InterpolatedStringText);

                    if (textStart is int from && textEnd is int to)
                    {
                        textToken.Span = ExpressionSpan.FromBounds(from, to);
                    }

                    yield return textToken;
                }

                if (stop != StringLiteralStop.OpeningBrace)
                {
                    var endOfString = TokenFrom(ExpressionToken.SingleQuote.ToString(), ExpressionTokenCategory.EndOfInterpolatedString);

                    if (textEnd is int closingQuote && stop == StringLiteralStop.ClosingQuote)
                    {
                        endOfString.Span = new ExpressionSpan(closingQuote, 1);
                    }

                    EndStringLiteral(stream, text, stop);

                    yield return endOfString;

                    yield break;
                }

                // The "{" has been consumed along with the text before it.

                var startOfInterpolation = TokenFrom(ExpressionToken.OpenCurlyBrace.ToString(), ExpressionTokenCategory.StartOfInterpolation);

                if (textEnd is int openingBrace)
                {
                    startOfInterpolation.Span = new ExpressionSpan(openingBrace, 1);
                }

                yield return startOfInterpolation;

                while (!stream.IsCompleted && stream.CurrentToken != ExpressionToken.CloseCurlyBrace)
                {
                    foreach (var token in ReadTokenFrom(stream, mode))
                    {
                        yield return token;
                    }
                }

                if (stream.IsCompleted)
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedEndOfInterpolationInStringLiteralButFoundEndOfExpression);
                }

                var closingBrace = OffsetOf(stream);

                yield return WithSpanFrom(closingBrace, stream, TokenFromCurrent(stream, ExpressionTokenCategory.EndOfInterpolation));

                textStart = OffsetOf(stream);
                text = ReadStringLiteralText(stream, out textEnd, out stop);
            }
        }

        /// <summary>
        /// What ended a piece of a string literal's text.
        /// </summary>
        private enum StringLiteralStop
        {
            ClosingQuote,
            OpeningBrace,
            EndOfExpression
        }

        /// <summary>
        /// Reads the text of a string literal up to its closing quote or the "{" that starts an interpolated expression,
        /// either of which is consumed as well, or to the end of the expression. A quote or a brace is written in the text
        /// as two of them ('', {{ or }}), and a "}" on its own is an error. A backslash is text like any other character
        /// (e.g. the "\d" of a pattern, or 'C:\'). The offset where the text ends (where what ended it is) is given too.
        /// </summary>
        private string ReadStringLiteralText(ITokenStream<char> stream, out int? textEnd, out StringLiteralStop stop)
        {
            var text = new StringBuilder();

            while (true)
            {
                textEnd = OffsetOf(stream);

                if (stream.IsCompleted)
                {
                    stop = StringLiteralStop.EndOfExpression;

                    return text.ToString();
                }

                var current = stream.ConsumeCurrent();

                if (current == ExpressionToken.SingleQuote && !TryConsumeSecond(stream, ExpressionToken.SingleQuote))
                {
                    stop = StringLiteralStop.ClosingQuote;

                    return text.ToString();
                }

                if (current == ExpressionToken.OpenCurlyBrace && !TryConsumeSecond(stream, ExpressionToken.OpenCurlyBrace))
                {
                    stop = StringLiteralStop.OpeningBrace;

                    return text.ToString();
                }

                if (current == ExpressionToken.CloseCurlyBrace && !TryConsumeSecond(stream, ExpressionToken.CloseCurlyBrace))
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.UnableToUseSingleClosingBraceInStringLiteral)
                        .WithSpan(textEnd is int brace ? new ExpressionSpan(brace, 1) : default(ExpressionSpan?));
                }

                text.Append(current);
            }
        }

        /// <summary>
        /// Consumes the character after one that has just been consumed when it's the same one, which makes the two of them
        /// a single character of text (e.g. the '' of 'it''s').
        /// </summary>
        private static bool TryConsumeSecond(ITokenStream<char> stream, char character)
        {
            return !stream.IsCompleted && stream.TryMatchNextAndConsume(x => x == character);
        }

        /// <summary>
        /// Checks how a string literal ended, once its closing quote has been consumed (or the expression has ended
        /// without one). A backslash doesn't escape a quote, so a quote after one ends the literal. When it's followed by
        /// more text (e.g. 'it\'s'), the backslash was most likely meant to escape it, as it once did, which is reported.
        /// </summary>
        private void EndStringLiteral(ITokenStream<char> stream, string lastText, StringLiteralStop stop)
        {
            if (stop == StringLiteralStop.EndOfExpression)
            {
                ConsumeClosingQuote(stream);
            }

            if (lastText.EndsWith("\\") && !stream.IsCompleted && (char.IsLetterOrDigit(stream.CurrentToken) || stream.CurrentToken == ExpressionToken.SingleQuote))
            {
                throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.UnableToEscapeQuoteWithBackslashInStringLiteral, lastText);
            }
        }

        /// <summary>
        /// Consumes the closing quote of a quoted value (e.g. 'text' or into 'name'), which must be there.
        /// </summary>
        private void ConsumeClosingQuote(ITokenStream<char> stream)
        {
            if (stream.IsCompleted)
            {
                throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedTokenButFoundEndOfExpression, ExpressionToken.SingleQuote);
            }

            stream.ConsumeCurrent();
        }

        /// <summary>
        /// Extends the span of a string literal, whose value doesn't include its quotes, to cover them.
        /// </summary>
        private static ExpressionSpan IncludeQuotes(string expression, ExpressionToken token, ExpressionSpan span)
        {
            if (token.Category != ExpressionTokenCategory.StringLiteral)
            {
                return span;
            }

            var start = span.Start > 0 && expression[span.Start - 1] == ExpressionToken.SingleQuote ? span.Start - 1 : span.Start;
            var end = span.End < expression.Length && expression[span.End] == ExpressionToken.SingleQuote ? span.End + 1 : span.End;

            return ExpressionSpan.FromBounds(start, end);
        }

        /// <summary>
        /// Gets where a token is, given the characters consumed since the previous token. Most tokens are written exactly
        /// as their value (e.g. "#", "valueOf", or "@x"), which is then found at the end or the start of those characters.
        /// Otherwise (e.g. a string literal, whose value has no quotes), the token covers all of them except leading
        /// whitespace, since some characters are consumed without becoming a token of their own (e.g. "->").
        /// </summary>
        private static ExpressionSpan GetTokenSpan(string expression, ExpressionToken token, int previousEnd, int end)
        {
            // Some tokens take their value from a character after them, e.g. "==" has the value of the following space,
            // so a value that is only whitespace isn't looked for and the span covers what was consumed instead.
            var value = string.IsNullOrWhiteSpace(token.Value) ? string.Empty : token.Value;
            var start = end - value.Length;

            if (value.Length > 0 && start >= previousEnd && string.CompareOrdinal(expression, start, value, 0, value.Length) == 0)
            {
                return new ExpressionSpan(start, value.Length);
            }

            start = previousEnd;

            while (start < end && char.IsWhiteSpace(expression[start]))
            {
                start++;
            }

            // E.g. "@x" followed by the "?" of a null-safe dereference ("@x?.y"), which is consumed with it.
            if (value.Length > 0 && start + value.Length <= end && string.CompareOrdinal(expression, start, value, 0, value.Length) == 0)
            {
                return new ExpressionSpan(start, value.Length);
            }

            var trimmedEnd = end;

            while (trimmedEnd > start && char.IsWhiteSpace(expression[trimmedEnd - 1]))
            {
                trimmedEnd--;
            }

            return ExpressionSpan.FromBounds(start, trimmedEnd);
        }

        public override IEnumerable<ExpressionToken> ReadTokenFrom(ITokenStream<char> stream, EvaluationMode mode)
        {
            if (stream.CurrentToken == ExpressionToken.OpenParentheses)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.OpenParenthesesGroup);
            }
            else if (stream.CurrentToken == ExpressionToken.CloseParentheses)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.CloseParenthesesGroup);
            }
            else if (stream.CurrentToken == ExpressionToken.Equal)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken != ExpressionToken.Equal)
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedDoubleEqualForEqualityComparisonButFoundSingleEqual);
                }

                // Operators consume only their own characters, so that whatever follows them (e.g. the "1" in "@x==1")
                // is read as the next token rather than being taken as part of the operator.
                stream.ConsumeCurrent();

                yield return TokenFrom("==", ExpressionTokenCategory.EqualComparison);
            }
            else if (stream.CurrentToken == ExpressionToken.Not)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken == ExpressionToken.Equal)
                {
                    stream.ConsumeCurrent();

                    yield return TokenFrom("!=", ExpressionTokenCategory.NotEqualComparison);
                }
                else
                {
                    yield return TokenFrom(ExpressionToken.Not.ToString(), ExpressionTokenCategory.LogicalNot);
                }
            }
            else if (stream.CurrentToken == ExpressionToken.LessThan)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken == ExpressionToken.Equal)
                {
                    stream.ConsumeCurrent();

                    yield return TokenFrom("<=", ExpressionTokenCategory.LessThanOrEqualComparison);
                }
                else
                {
                    yield return TokenFrom("<", ExpressionTokenCategory.LessThanComparison);
                }
            }
            else if (stream.CurrentToken == ExpressionToken.GreaterThan)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken == ExpressionToken.Equal)
                {
                    stream.ConsumeCurrent();

                    yield return TokenFrom(">=", ExpressionTokenCategory.GreaterThanOrEqualComparison);
                }
                else
                {
                    yield return TokenFrom(">", ExpressionTokenCategory.GreaterThanComparison);
                }
            }
            else if (stream.CurrentToken == ExpressionToken.Plus)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.Addition);
            }
            else if (stream.CurrentToken == ExpressionToken.Star)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.Multiplication);
            }
            else if (stream.CurrentToken == ExpressionToken.ForwardSlash)
            {
                yield return IsWhereRegexLiteralStarts(stream)
                    ? TokenForRegexLiteral(stream)
                    : TokenFromCurrent(stream, ExpressionTokenCategory.Division);
            }
            else if (stream.CurrentToken == ExpressionToken.Percent)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.Modulo);
            }
            else if (stream.CurrentToken == ExpressionToken.Discard)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.Discard);
            }
            else if (stream.CurrentToken == ExpressionToken.And)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken == ExpressionToken.And)
                {
                    stream.ConsumeCurrent();

                    yield return TokenFrom("&&", ExpressionTokenCategory.LogicalAnd);
                }
                else
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedLogicalAndOperatorButFoundSingleAmpersand);
                }
            }
            else if (stream.CurrentToken == ExpressionToken.Or)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken == ExpressionToken.Or)
                {
                    stream.ConsumeCurrent();

                    yield return TokenFrom("||", ExpressionTokenCategory.LogicalOr);
                }
                else
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedLogicalOrOperatorButFoundSinglePipe);
                }
            }
            else if (stream.CurrentToken == ExpressionToken.OpenSquareBracket)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.StartOfIndexerOrArrayLiteral);

                var operations = new List<ExpressionToken[]>();

                while (stream.CurrentToken != ExpressionToken.CloseSquareBracket)
                {
                    foreach(var token in ReadTokenFrom(stream, mode))
                    {
                        yield return token;
                    }
                }
                
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.EndOfIndexerOrArrayLiteral);
            }
            else if (stream.CurrentToken == ExpressionToken.OpenCurlyBrace)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.StartOfObjectLiteral);

                while (stream.CurrentToken != ExpressionToken.CloseCurlyBrace)
                {
                    foreach(var token in ReadTokenFrom(stream, mode))
                    {
                        yield return token;
                    }
                }
                
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.EndOfObjectLiteral);
            }
            else if (stream.CurrentToken == ExpressionToken.ArrowBody || stream.CurrentToken == ExpressionToken.Minus)
            {
                var arrowStart = OffsetOf(stream);
                var minusToken = TokenFromCurrent(stream, ExpressionTokenCategory.Subtraction);

                if (stream.CurrentToken == ExpressionToken.ArrowHead)
                {
                    stream.ConsumeCurrent();

                    foreach (var token in ReadPipedMethodCallStart(stream, arrowStart))
                    {
                        yield return token;
                    }
                }
                else
                {
                    yield return minusToken;
                }
            }
            else if (stream.CurrentToken == ExpressionToken.Hash)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.StartOfMethodCall);

                // A method in a namespace may be called by its qualified name, whose parts are separated by dots (e.g. "#acme.reverse(").
                yield return TokenUntilNotMatchedWith(stream, ExpressionTokenCategory.Identifier, x => char.IsLetterOrDigit(x) || x == ExpressionToken.Dot);

                // Only the method's own parenthesis starts its parameters, since its first parameter may be parenthesized too (e.g. "#roundTo((@a + @b), 2)").

                yield return stream.CurrentToken == ExpressionToken.OpenParentheses
                    ? TokenFromCurrent(stream, ExpressionTokenCategory.StartOfMethodParameters)
                    : TokenUntilNotMatchedWith(stream, ExpressionTokenCategory.StartOfMethodParameters, x => x == ExpressionToken.OpenParentheses);
            }
            else if (stream.CurrentToken == ExpressionToken.At)
            {
                var variable = TokenForVariable(stream);

                var isNullSafeVariableDereference = stream.CurrentToken == ExpressionToken.QuestionMark;

                // Where the "?" of a null-safe dereference is, when it has been consumed with what comes before it (e.g. the
                // "?" of "@x?.a" with "@x"), since it belongs to the dereference that follows (e.g. "?.a").
                var nullSafeStart = default(int?);

                if (isNullSafeVariableDereference)
                {
                    nullSafeStart = OffsetOf(stream);
                    stream.ConsumeCurrent();

                    // A null-conditional pipe straight from the variable (e.g. "@x?->#trim()") ends what's read with it.

                    if (stream.CurrentToken == ExpressionToken.ArrowBody)
                    {
                        yield return variable;

                        foreach (var token in ReadNullConditionalPipedMethodCallStart(stream))
                        {
                            yield return token;
                        }

                        yield break;
                    }

                    // A null coalesce straight from the variable (e.g. "@x??1") also ends what's read with it.

                    if (stream.CurrentToken == ExpressionToken.QuestionMark)
                    {
                        stream.ConsumeCurrent();

                        yield return variable;
                        yield return TokenFrom("??", ExpressionTokenCategory.NullCoalescing);

                        yield break;
                    }

                    if (stream.CurrentToken != ExpressionToken.Dot)
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedDotAfterQuestionMarkForNullSafePropertyAccessButFoundDifferentToken, stream.CurrentToken);
                    }

                    // We're not consuming the dot here, we'll wait until down below handles path dereferencing that needs it to be there.

                    variable = new ExpressionToken(variable.Value, ExpressionTokenCategory.NullSafeRangeVariableDereference, providesNullSafeAccess: true);
                }

                yield return variable;

                if (stream.CurrentToken == ExpressionToken.Semicolon)
                {
                    stream.ConsumeCurrent();

                    while (stream.CurrentToken == ExpressionToken.Whitespace)
                    {
                        stream.ConsumeCurrent();
                    }

                    // The only use case we have for a semicolon after a range variable is in reading
                    // off the current loop iteration index in a foreach loop, so the second variable is
                    // not allowed to be indexed/sliced. Don't check for a square bracket here to avoid that.

                    if (stream.CurrentToken != ExpressionToken.At)
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedRangeVariableAfterSemicolonButFoundTokenInstead, stream.CurrentToken);
                    }

                    yield return TokenForVariable(stream);
                }

                if (stream.CurrentToken == ExpressionToken.Whitespace)
                {
                    while (stream.CurrentToken == ExpressionToken.Whitespace)
                    {
                        stream.ConsumeCurrent();
                    }

                    if (stream.CurrentToken == ExpressionToken.LetterI)
                    {
                        var token = TokenUntilMatchedWith(stream, ExpressionTokenCategory.In, ExpressionToken.Whitespace);

                        if (token.Value != ExpressionToken.In)
                        {
                            throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedInKeywordButFoundUnexpectedToken, token.Value);
                        }

                        yield return token;
                    }
                }
                else
                {
                    // The variable itself can be indexed or sliced before its properties are dereferenced (e.g. "@x[0].name").

                    foreach (var indexerToken in ReadPropertyIndexerIfPresent(stream, mode))
                    {
                        yield return indexerToken;
                    }

                    // Set when the "?" of a null-safe dereference (e.g. "@x.a?.b") has been consumed along with the property before it.
                    var isAfterNullSafeQuestionMark = false;

                    while (isAfterNullSafeQuestionMark || stream.CurrentToken == ExpressionToken.Dot || stream.CurrentToken == ExpressionToken.QuestionMark)
                    {
                        var isNullSafeReference = isAfterNullSafeQuestionMark || stream.CurrentToken == ExpressionToken.QuestionMark;

                        if (isNullSafeReference)
                        {
                            if (!isAfterNullSafeQuestionMark)
                            {
                                nullSafeStart = OffsetOf(stream);
                                stream.ConsumeCurrent();

                                // A null coalesce from the dereferenced property (e.g. "@x?.name??'none'") ends the chain of properties.

                                if (stream.CurrentToken == ExpressionToken.QuestionMark)
                                {
                                    stream.ConsumeCurrent();

                                    yield return TokenFrom("??", ExpressionTokenCategory.NullCoalescing);

                                    break;
                                }

                                // A null-conditional pipe from the dereferenced property (e.g. "@x.name?->#trim()") ends the chain of properties.

                                if (stream.CurrentToken == ExpressionToken.ArrowBody)
                                {
                                    foreach (var pipedToken in ReadNullConditionalPipedMethodCallStart(stream))
                                    {
                                        yield return pipedToken;
                                    }

                                    break;
                                }

                                if (stream.CurrentToken != ExpressionToken.Dot)
                                {
                                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedDotAfterQuestionMarkForNullSafePropertyAccessButFoundDifferentToken, stream.CurrentToken);
                                }
                            }

                            isAfterNullSafeQuestionMark = false;

                            var start = nullSafeStart ?? OffsetOf(stream);

                            nullSafeStart = null;
                            stream.ConsumeCurrent();

                            yield return WithSpanFrom(start, stream, TokenForPropertyName(stream, ExpressionTokenCategory.NullSafePropertyDereference));

                            foreach (var indexerToken in ReadPropertyIndexerIfPresent(stream, mode))
                            {
                                yield return indexerToken;
                            }
                        }
                        else
                        {
                            var start = OffsetOf(stream);

                            stream.ConsumeCurrent();

                            if (stream.CurrentToken == ExpressionToken.Dot)
                            {
                                stream.ConsumeCurrent();

                                yield return WithSpanFrom(start, stream, new ExpressionToken("..", ExpressionTokenCategory.RangeExpressionOperator));
                            }
                            else
                            {
                                var token = WithSpanFrom(nullSafeStart ?? start, stream, TokenForPropertyName(stream, ExpressionTokenCategory.PropertyDereference));

                                nullSafeStart = null;

                                if (stream.CurrentToken == ExpressionToken.QuestionMark)
                                {
                                    nullSafeStart = OffsetOf(stream);
                                    stream.ConsumeCurrent();

                                    // A null coalesce (e.g. "@x.name??'none'") isn't a null-safe dereference, so the property stays as it is.

                                    if (stream.CurrentToken == ExpressionToken.QuestionMark)
                                    {
                                        stream.ConsumeCurrent();

                                        yield return token;
                                        yield return TokenFrom("??", ExpressionTokenCategory.NullCoalescing);

                                        break;
                                    }

                                    yield return new ExpressionToken(token.Value, ExpressionTokenCategory.NullSafePropertyDereference) { Span = token.Span };

                                    if (stream.CurrentToken == ExpressionToken.ArrowBody)
                                    {
                                        foreach (var pipedToken in ReadNullConditionalPipedMethodCallStart(stream))
                                        {
                                            yield return pipedToken;
                                        }

                                        break;
                                    }

                                    if (stream.CurrentToken != ExpressionToken.Dot)
                                    {
                                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedDotAfterQuestionMarkForNullSafePropertyAccessButFoundDifferentToken, stream.CurrentToken);
                                    }

                                    isAfterNullSafeQuestionMark = true;
                                }
                                else
                                {
                                    yield return token;

                                    foreach (var indexerToken in ReadPropertyIndexerIfPresent(stream, mode))
                                    {
                                        yield return indexerToken;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            else if (stream.CurrentToken == ExpressionToken.LetterA)
            {
                var token = TokenUntilMatchedWith(stream, ExpressionTokenCategory.As, ExpressionToken.Whitespace, ExpressionToken.CloseParentheses);

                if (token.Value != ExpressionToken.As)
                {
                    if (token.Value != ExpressionToken.Array)
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedAsKeywordButFoundUnexpectedToken, token.Value);
                    }

                    token = new ExpressionToken(token.Value, ExpressionTokenCategory.TypeLiteral);
                }

                yield return token;
            }
            else if (stream.CurrentToken == ExpressionToken.LetterI)
            {
                // A "." or "^" ends it too, for the "in" of an array pattern's segment that's straight before its range
                // (e.g. "_ in..^3").

                var token = TokenUntilMatchedWith(stream, ExpressionTokenCategory.Into, ExpressionToken.Whitespace, ExpressionToken.CloseParentheses, ExpressionToken.Dot, ExpressionToken.RangeEndIndexer);

                if (token.Value == ExpressionToken.In)
                {
                    // The "in" of an array pattern's segment (e.g. "[_, 2 in ..^3]"). A variable reads its own "in"
                    // (e.g. "@x in $.items"), so this is one after anything else.

                    yield return new ExpressionToken(token.Value, ExpressionTokenCategory.In);
                }
                else if (token.Value != ExpressionToken.Into)
                {
                    if (token.Value != ExpressionToken.Integer)
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedIntoKeywordButFoundUnexpectedToken, token.Value);
                    }

                    yield return new ExpressionToken(token.Value, ExpressionTokenCategory.TypeLiteral);
                }
                else
                {
                    if (mode == EvaluationMode.PropertyValue)
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedNamedPropertyOrRangeVariableButFoundUnexpectedToken, stream.CurrentToken, stream.Position);
                    }

                    // The keyword is its own token so that the parser can tell "#method() into @x" from a method call
                    // that is mistakenly followed by a variable ("#method() @x").
                    yield return token;

                    while (stream.CurrentToken == ExpressionToken.Whitespace)
                    {
                        stream.ConsumeCurrent();
                    }

                    if (stream.CurrentToken == ExpressionToken.SingleQuote)
                    {
                        var openingQuote = OffsetOf(stream);

                        stream.ConsumeCurrent();

                        yield return TokenForQuotedText(stream, ExpressionTokenCategory.GeneratedNameIdentifier, openingQuote);
                    }
                    else if (stream.CurrentToken == ExpressionToken.At)
                    {
                        yield return TokenForVariable(stream);
                    }
                    else
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedStringLiteralPropertyNameButFoundDifferentToken, stream.CurrentToken);
                    }
                }
            }
            else if (stream.CurrentToken == ExpressionToken.Colon)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.LambdaSeparatorOrObjectLiteralPropertySeparator);
            }
            else if (stream.CurrentToken == ExpressionToken.Comma)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.ParameterSeparator);
            }
            else if (stream.CurrentToken == ExpressionToken.SingleQuote)
            {
                foreach (var token in ReadStringLiteral(stream, mode))
                {
                    yield return token;
                }
            }
            else if (stream.CurrentToken == ExpressionToken.DollarSign)
            {
                yield return TokenForPath(stream, out var isPathPiped);

                if (isPathPiped)
                {
                    // The path's "->" has just been consumed with it.
                    foreach (var pipedToken in ReadPipedMethodCallStart(stream, OffsetOf(stream) - 2))
                    {
                        yield return pipedToken;
                    }
                }
            }
            else if (stream.CurrentToken == ExpressionToken.QuestionMark)
            {
                stream.ConsumeCurrent();

                if (stream.CurrentToken == ExpressionToken.QuestionMark)
                {
                    stream.ConsumeCurrent();

                    yield return TokenFrom("??", ExpressionTokenCategory.NullCoalescing);
                }
                else if (stream.CurrentToken == ExpressionToken.ArrowBody)
                {
                    // A null-conditional pipe after a method call, indexer or parenthesized expression (e.g. "#valueOf($.a)?->#trim()").

                    foreach (var token in ReadNullConditionalPipedMethodCallStart(stream))
                    {
                        yield return token;
                    }
                }
                else
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedNullCoalescingOperatorButFoundSingleQuestionMark);
                }
            }
            else if (stream.CurrentToken == ExpressionToken.RangeEndIndexer)
            {
                yield return TokenFromCurrent(stream, ExpressionTokenCategory.RangeEndIndexer);
            }
            else if (char.IsNumber(stream.CurrentToken) || stream.CurrentToken == ExpressionToken.DecimalPoint || stream.CurrentToken == ExpressionToken.Caret)
            {
                if (char.IsNumber(stream.CurrentToken))
                {
                    var number = TokenUntilNotMatchedWith(stream, ExpressionTokenCategory.NumericLiteral, char.IsNumber);
                    var dotStart = OffsetOf(stream);

                    if (stream.TryMatchNextAndConsume(x => x == ExpressionToken.Dot))
                    {
                        if (stream.TryMatchNextAndConsume(x => x == ExpressionToken.Dot))
                        {
                            // The number is read along with the range operator after it (e.g. "1.." in "[1..3]"), so it ends where that starts.
                            if (dotStart is int numberEnd)
                            {
                                number.Span = ExpressionSpan.FromBounds(numberEnd - number.Value.Length, numberEnd);
                            }

                            yield return number;

                            yield return WithSpanFrom(dotStart, stream, TokenFrom("..", ExpressionTokenCategory.RangeExpressionOperator));
                        }
                        else
                        {
                            var precision = TokenUntilNotMatchedWith(stream, ExpressionTokenCategory.NumericLiteral, char.IsNumber);

                            yield return TokenFrom($"{number.Value}.{precision.Value}", ExpressionTokenCategory.NumericLiteral);
                        }
                    }
                    else
                    {
                        yield return number;
                    }
                }
                else if (OffsetOf(stream) is var rangeStart && stream.TryMatchNextAndConsume(x => x == ExpressionToken.Dot))
                {
                    if (stream.TryMatchNextAndConsume(x => x == ExpressionToken.Dot))
                    {
                        yield return WithSpanFrom(rangeStart, stream, TokenFrom("..", ExpressionTokenCategory.RangeExpressionOperator));
                    }
                    else if (stream.TryMatchNextAndConsume(char.IsNumber))
                    {
                        var precision = TokenUntilNotMatchedWith(stream, ExpressionTokenCategory.NumericLiteral, char.IsNumber);
                        yield return TokenFrom($"0.{precision.Value}", ExpressionTokenCategory.NumericLiteral);
                    }
                    else
                    {
                        throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.ExpectedDotForRangeOperatorOrNumericPrecisionButFoundDifferentToken, stream.CurrentToken);
                    }
                }
                else if (stream.TryMatchNextAndConsume(x => x == ExpressionToken.Caret))
                {
                    yield return TokenFrom(ExpressionToken.Caret.ToString(), ExpressionTokenCategory.IndexFromEndOperator);

                    foreach(var token in ReadTokenFrom(stream, mode))
                    {
                        yield return token;
                    }
                }
                else
                {
                    throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.UnrecognizedNumericLiteralFormat, stream.CurrentToken);
                }
            }
            else if (char.IsLetter(stream.CurrentToken))
            {
                // A "]" or "}" ends it too, for one that's the last element of an array literal (e.g. [1, null]), or that ends
                // an object literal or an expression interpolated in a string literal (e.g. 'Found: {true}').

                var possibleBoolToken = TokenUntilMatchedWith(stream, ExpressionTokenCategory.BooleanLiteral, ExpressionToken.Comma, ExpressionToken.CloseParentheses, ExpressionToken.Whitespace, ExpressionToken.CloseSquareBracket, ExpressionToken.CloseCurlyBrace);

                if (bool.TryParse(possibleBoolToken.Value, out var value))
                {
                    yield return possibleBoolToken;
                }                             
                else
                {
                    // We currently allow the use of raw text to be interpreted as either a boolean value, null value, or a type literal value.
                    // This causes problems when the user wants to return a non-expression string, so if it's not any of the ones we're
                    // looking for we'll just assume that the entire value must be a string literal and move on from there without trying
                    // to evaluate it further.

                    var typeLiterals = new HashSet<string> { "array", "object", "integer", "decimal", "boolean", "string" };

                    yield return possibleBoolToken.Value switch
                    {
                        "null" => TokenFrom(ExpressionToken.NullLiteral, ExpressionTokenCategory.NullLiteral),
                        var x when typeLiterals.Contains(x) => TokenFrom(x, ExpressionTokenCategory.TypeLiteral),
                        var x => new ExpressionToken(x + TokenUntilMatchedWith(stream, ExpressionTokenCategory.StringLiteral).Value, ExpressionTokenCategory.StringLiteral)                        
                    };
                }
            }
            else if (stream.CurrentToken == ExpressionToken.Whitespace)
            {
                stream.ConsumeCurrent();
            }
            else
            {
                throw _messageProvider.CreateErrorFor<TokenReader>(MessageCategory.Parsing, ExceptionCode.UnableToCategorizeTokenAtPosition, stream.CurrentToken, stream.Position);
            }
        }
    }    
}
