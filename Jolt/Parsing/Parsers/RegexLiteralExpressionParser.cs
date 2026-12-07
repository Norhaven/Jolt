using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using System;
using System.Text.RegularExpressions;

namespace Jolt.Parsing.Parsers
{
    internal sealed class RegexLiteralExpressionParser : SpecializedExpressionParser
    {
        public override AtomType AtomType => AtomType.RegexLiteral;

        public RegexLiteralExpressionParser(ExpressionReader reader, IAtomExpressionParser atomParser)
            : base(reader, atomParser)
        {
        }

        public override bool CanParse(IJsonContext context)
        {
            return IsInCategory(ExpressionTokenCategory.RegexLiteral);
        }

        public override bool TryParse(IJsonContext context, out Expression? expression)
        {
            expression = default;

            if (!IsInCategory(ExpressionTokenCategory.RegexLiteral))
            {
                return false;
            }

            var token = _reader.ConsumeCurrent();
            var text = token.Value;

            // The tokenizer has already checked the flags, which are whatever follows the closing slash.

            var closingSlash = text.LastIndexOf(ExpressionToken.ForwardSlash);
            var pattern = text.Substring(1, closingSlash - 1);
            var flags = text.Substring(closingSlash + 1);

            if (pattern.Length == 0)
            {
                throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToParseRegexLiteralPattern, text, "since it has no pattern between its slashes")
                    .WithSpan(token.Span);
            }

            Regex regex;

            try
            {
                // The default timeout is used here, since parsing doesn't have the options. A method that's given the
                // regex uses it as it is when its options have the same timeout, and builds another when they don't.

                regex = new Regex(pattern, ToOptions(flags), JoltOptions.DefaultRegexMatchTimeout);
            }
            catch (ArgumentException ex)
            {
                throw context.CreateParsingErrorFor<ExpressionParser>(ExceptionCode.UnableToParseRegexLiteralPattern, text, ex.Message)
                    .WithSpan(token.Span);
            }

            expression = new RegexLiteralExpression(text, pattern, flags, regex).WithSpan(token.Span);

            return true;
        }

        /// <summary>
        /// Gets the options that a regex literal's flags give. Case is ignored by the rules of no particular culture, so
        /// that a pattern matches the same text wherever it's run.
        /// </summary>
        private static RegexOptions ToOptions(string flags)
        {
            var options = RegexOptions.CultureInvariant;

            foreach (var flag in flags)
            {
                options |= flag switch
                {
                    'i' => RegexOptions.IgnoreCase,
                    'm' => RegexOptions.Multiline,
                    's' => RegexOptions.Singleline,
                    'x' => RegexOptions.IgnorePatternWhitespace,
                    'n' => RegexOptions.ExplicitCapture,
                    _ => RegexOptions.None
                };
            }

            return options;
        }
    }
}
