using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Parsing;
using Jolt.Testing.Assertions;
using System.Linq;
using Xunit;

namespace Jolt.Testing.Unit
{
    public abstract class TokenReaderTests
    {
        private static string ReadSpans(string expression)
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var tokens = reader.ReadToEnd(expression, EvaluationMode.PropertyValue).Select(x =>
            {
                var span = x.Span ?? new ExpressionSpan(0, 0);

                return $"{x.Category} {expression.Substring(span.Start, span.Length)}";
            });

            return string.Join(" | ", tokens);
        }

        [Theory]
        [InlineData("#trim(@x)->#toUpperCase()", "StartOfMethodCall # | Identifier trim | StartOfMethodParameters ( | RangeVariable @x | CloseParenthesesGroup ) | StartOfPipedMethodCall -># | Identifier toUpperCase | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        [InlineData("#a() -> #b()", "StartOfMethodCall # | Identifier a | StartOfMethodParameters ( | CloseParenthesesGroup ) | StartOfPipedMethodCall -> # | Identifier b | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        [InlineData("$.a->#trim()", "PathLiteral $.a | StartOfPipedMethodCall -># | Identifier trim | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        [InlineData("@x?->#trim()", "RangeVariable @x | StartOfNullConditionalPipedMethodCall ?-># | Identifier trim | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        [InlineData("#valueOf($.a)?->#trim()", "StartOfMethodCall # | Identifier valueOf | StartOfMethodParameters ( | PathLiteral $.a | CloseParenthesesGroup ) | StartOfNullConditionalPipedMethodCall ?-># | Identifier trim | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        public void ReadToEnd_WithPipe_ShouldCoverItsArrow(string expression, string expected)
        {
            ReadSpans(expression).Should().Be(expected, "because the start of a piped method call includes the arrow before its '#'");
        }

        [Theory]
        [InlineData("@x.a.b", "RangeVariable @x | PropertyDereference .a | PropertyDereference .b")]
        [InlineData("@x?.a?.b", "NullSafeRangeVariableDereference @x | NullSafePropertyDereference ?.a | NullSafePropertyDereference ?.b")]
        [InlineData("@x.a?.b?->#t()", "RangeVariable @x | NullSafePropertyDereference .a | NullSafePropertyDereference ?.b | StartOfNullConditionalPipedMethodCall ?-># | Identifier t | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        [InlineData("@x[0].name", "RangeVariable @x | StartOfIndexerOrArrayLiteral [ | NumericLiteral 0 | EndOfIndexerOrArrayLiteral ] | PropertyDereference .name")]
        [InlineData("@x.a ?? 1", "RangeVariable @x | PropertyDereference .a | NullCoalescing ?? | NumericLiteral 1")]
        public void ReadToEnd_WithPropertyDereference_ShouldCoverItsOperator(string expression, string expected)
        {
            ReadSpans(expression).Should().Be(expected, "because a dereference includes its '.' or '?.'");
        }

        [Theory]
        [InlineData("@y[1..3]", "RangeVariable @y | StartOfIndexerOrArrayLiteral [ | NumericLiteral 1 | RangeExpressionOperator .. | NumericLiteral 3 | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("@y[..3]", "RangeVariable @y | StartOfIndexerOrArrayLiteral [ | RangeExpressionOperator .. | NumericLiteral 3 | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("@y[1..]", "RangeVariable @y | StartOfIndexerOrArrayLiteral [ | NumericLiteral 1 | RangeExpressionOperator .. | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("@y[12..34]", "RangeVariable @y | StartOfIndexerOrArrayLiteral [ | NumericLiteral 12 | RangeExpressionOperator .. | NumericLiteral 34 | EndOfIndexerOrArrayLiteral ]")]
        public void ReadToEnd_WithRange_ShouldCoverItsOperator(string expression, string expected)
        {
            ReadSpans(expression).Should().Be(expected, "because a range operator covers its '..'");
        }

        [Theory]
        [InlineData("[_ in ..]", "StartOfIndexerOrArrayLiteral [ | Discard _ | In in | RangeExpressionOperator .. | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("[2 in ..^3, _]", "StartOfIndexerOrArrayLiteral [ | NumericLiteral 2 | In in | RangeExpressionOperator .. | RangeEndIndexer ^ | NumericLiteral 3 | ParameterSeparator , | Discard _ | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("['a' in 1..4]", "StartOfIndexerOrArrayLiteral [ | StringLiteral 'a' | In in | NumericLiteral 1 | RangeExpressionOperator .. | NumericLiteral 4 | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("[_ in..^1]", "StartOfIndexerOrArrayLiteral [ | Discard _ | In in | RangeExpressionOperator .. | RangeEndIndexer ^ | NumericLiteral 1 | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("[@rest in ..]", "StartOfIndexerOrArrayLiteral [ | RangeVariable @rest | In in | RangeExpressionOperator .. | EndOfIndexerOrArrayLiteral ]")]
        public void ReadToEnd_WithArrayPatternSegment_ShouldReadItsInAndRange(string expression, string expected)
        {
            ReadSpans(expression).Should().Be(expected, "because a segment's 'in' is a keyword of its own, followed by its range");
        }

        [Fact]
        public void ReadToEnd_WithMisspelledInto_ShouldStillBeAnError()
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));

            var error = Assert.ThrowsAny<JoltException>(() => reader.ReadToEnd("#foreach(@x in $.a) intoo 'b'", EvaluationMode.PropertyName).ToArray());

            error.Code.Should().Be(ExceptionCode.ExpectedIntoKeywordButFoundUnexpectedToken, "because only 'in', 'into' and 'integer' are words that start with 'i'");
        }

        [Theory]
        [InlineData("[1, null]", "StartOfIndexerOrArrayLiteral [ | NumericLiteral 1 | ParameterSeparator , | NullLiteral null | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("[true]", "StartOfIndexerOrArrayLiteral [ | BooleanLiteral true | EndOfIndexerOrArrayLiteral ]")]
        [InlineData("{'a':false}", "StartOfObjectLiteral { | StringLiteral 'a' | LambdaSeparatorOrObjectLiteralPropertySeparator : | BooleanLiteral false | EndOfObjectLiteral }")]
        public void ReadToEnd_WithNullOrBooleanBeforeClosingBracket_ShouldEndItThere(string expression, string expected)
        {
            ReadSpans(expression).Should().Be(expected, "because a closing bracket isn't part of a null or boolean literal");
        }

        [Theory]
        [InlineData(@"#concat('it''s', 'a\b')", @"it's|a\b", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral 'it''s' | ParameterSeparator , | StringLiteral 'a\b' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('''', '''''')", "'|''", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral '''' | ParameterSeparator , | StringLiteral '''''' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('C:\', '\''')", @"C:\|\'", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral 'C:\' | ParameterSeparator , | StringLiteral '\''' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('', 'a')", "|a", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral '' | ParameterSeparator , | StringLiteral 'a' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('',@x)", "", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral '' | ParameterSeparator , | RangeVariable @x | CloseParenthesesGroup )")]
        public void ReadToEnd_WithDoubledQuote_ShouldIncludeOneInTheString(string expression, string expectedValues, string expectedSpans)
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var values = reader.ReadToEnd(expression, EvaluationMode.PropertyValue).Where(x => x.Category == ExpressionTokenCategory.StringLiteral).Select(x => x.Value);

            string.Join("|", values).Should().Be(expectedValues, "because two quotes are one quote in the string, and a backslash is text like any other character");
            ReadSpans(expression).Should().Be(expectedSpans, "because a string literal's span covers it as it's written");
        }

        [Theory]
        [InlineData("'a{@x}b'", "StartOfInterpolatedString ' | InterpolatedStringText a | StartOfInterpolation { | RangeVariable @x | EndOfInterpolation } | InterpolatedStringText b | EndOfInterpolatedString '")]
        [InlineData("'{ @x.a + 1 }{$.b}'", "StartOfInterpolatedString ' | StartOfInterpolation { | RangeVariable @x | PropertyDereference .a | Addition + | NumericLiteral 1 | EndOfInterpolation } | StartOfInterpolation { | PathLiteral $.b | EndOfInterpolation } | EndOfInterpolatedString '")]
        [InlineData("'{#t('}}', 'x')}'", "StartOfInterpolatedString ' | StartOfInterpolation { | StartOfMethodCall # | Identifier t | StartOfMethodParameters ( | StringLiteral '}}' | ParameterSeparator , | StringLiteral 'x' | CloseParenthesesGroup ) | EndOfInterpolation } | EndOfInterpolatedString '")]
        [InlineData("'{ { 'a': 1 } }'", "StartOfInterpolatedString ' | StartOfInterpolation { | StartOfObjectLiteral { | StringLiteral 'a' | LambdaSeparatorOrObjectLiteralPropertySeparator : | NumericLiteral 1 | EndOfObjectLiteral } | EndOfInterpolation } | EndOfInterpolatedString '")]
        [InlineData("'{{ {'a':1}}}'", "StartOfInterpolatedString ' | InterpolatedStringText {{  | StartOfInterpolation { | StringLiteral 'a' | LambdaSeparatorOrObjectLiteralPropertySeparator : | NumericLiteral 1 | EndOfInterpolation } | InterpolatedStringText }} | EndOfInterpolatedString '")]
        [InlineData("'a{'b{@x}'}'", "StartOfInterpolatedString ' | InterpolatedStringText a | StartOfInterpolation { | StartOfInterpolatedString ' | InterpolatedStringText b | StartOfInterpolation { | RangeVariable @x | EndOfInterpolation } | EndOfInterpolatedString ' | EndOfInterpolation } | EndOfInterpolatedString '")]
        [InlineData("'{true}'->#t()", "StartOfInterpolatedString ' | StartOfInterpolation { | BooleanLiteral true | EndOfInterpolation } | EndOfInterpolatedString ' | StartOfPipedMethodCall -># | Identifier t | StartOfMethodParameters ( | CloseParenthesesGroup )")]
        public void ReadToEnd_WithInterpolatedString_ShouldReadEachPartWhereItIs(string expression, string expected)
        {
            ReadSpans(expression).Should().Be(expected, "because an interpolated string is read as its text and the tokens of its expressions");
        }

        [Theory]
        [InlineData(@"'a{{b}}c'", "a{b}c", @"StringLiteral 'a{{b}}c'")]
        [InlineData(@"'\d{{3}}'", @"\d{3}", @"StringLiteral '\d{{3}}'")]
        [InlineData(@"'{{@x}}'", "{@x}", @"StringLiteral '{{@x}}'")]
        [InlineData(@"'\{@x}{{'", @"\|{", @"StartOfInterpolatedString ' | InterpolatedStringText \ | StartOfInterpolation { | RangeVariable @x | EndOfInterpolation } | InterpolatedStringText {{ | EndOfInterpolatedString '")]
        [InlineData(@"'{{{@x}}}'", @"{|}", @"StartOfInterpolatedString ' | InterpolatedStringText {{ | StartOfInterpolation { | RangeVariable @x | EndOfInterpolation } | InterpolatedStringText }} | EndOfInterpolatedString '")]
        public void ReadToEnd_WithDoubledBrace_ShouldIncludeOneInTheString(string expression, string expectedValues, string expectedSpans)
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var values = reader.ReadToEnd(expression, EvaluationMode.PropertyValue)
                .Where(x => x.Category == ExpressionTokenCategory.StringLiteral || x.Category == ExpressionTokenCategory.InterpolatedStringText)
                .Select(x => x.Value);

            string.Join("|", values).Should().Be(expectedValues, "because two braces are one brace of text rather than the start or end of an expression");
            ReadSpans(expression).Should().Be(expectedSpans, "because text covers the string as it's written");
        }

        [Theory]
        [InlineData("'a}b'", ExceptionCode.UnableToUseSingleClosingBraceInStringLiteral)]
        [InlineData("'{@x}}'", ExceptionCode.UnableToUseSingleClosingBraceInStringLiteral)]
        [InlineData(@"#concat('it\'s', 'a')", ExceptionCode.UnableToEscapeQuoteWithBackslashInStringLiteral)]
        [InlineData(@"{ 'it\'s': 1 }", ExceptionCode.UnableToEscapeQuoteWithBackslashInStringLiteral)]
        public void ReadToEnd_WithBraceOrQuoteThatIsNotEscaped_ShouldBeAnError(string expression, ExceptionCode expected)
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));

            var error = Assert.ThrowsAny<JoltException>(() => reader.ReadToEnd(expression, EvaluationMode.PropertyValue).ToArray());

            error.Code.Should().Be(expected, "because a '}' of text is written as two of them, and a backslash doesn't escape a quote");
        }

        [Theory]
        [InlineData("'a{@x")]
        [InlineData("'a{1")]
        public void ReadToEnd_WithInterpolationThatIsNotClosed_ShouldBeAnError(string expression)
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));

            var error = Assert.ThrowsAny<JoltException>(() => reader.ReadToEnd(expression, EvaluationMode.PropertyValue).ToArray());

            error.Code.Should().Be(ExceptionCode.ExpectedEndOfInterpolationInStringLiteralButFoundEndOfExpression, "because the expression has no '}' to end it");
        }

        [Fact]
        public void ReadToEnd_WithEscapedQuoteInGeneratedName_ShouldIncludeItInTheName()
        {
            const string expression = @"#foreach(@x in $.a) into 'it''s'";
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var name = reader.ReadToEnd(expression, EvaluationMode.PropertyName).Single(x => x.Category == ExpressionTokenCategory.GeneratedNameIdentifier);
            var span = name.Span ?? new ExpressionSpan(0, 0);

            name.Value.Should().Be("it's", "because an escaped quote is part of the name");
            expression.Substring(span.Start, span.Length).Should().Be(@"it''s", "because a generated name's span covers it as it's written, without its quotes");
        }
    }
}
