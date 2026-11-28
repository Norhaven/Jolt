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
        [InlineData(@"#concat('it\'s', 'a\b')", "it's|a\\b", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral 'it\'s' | ParameterSeparator , | StringLiteral 'a\b' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('\'', '\'\'')", "'|''", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral '\'' | ParameterSeparator , | StringLiteral '\'\'' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('C:\\', '\\\'')", @"C:\|\'", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral 'C:\\' | ParameterSeparator , | StringLiteral '\\\'' | CloseParenthesesGroup )")]
        [InlineData(@"#concat('', 'a')", "|a", @"StartOfMethodCall # | Identifier concat | StartOfMethodParameters ( | StringLiteral '' | ParameterSeparator , | StringLiteral 'a' | CloseParenthesesGroup )")]
        public void ReadToEnd_WithEscapedQuote_ShouldIncludeItInTheString(string expression, string expectedValues, string expectedSpans)
        {
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var values = reader.ReadToEnd(expression, EvaluationMode.PropertyValue).Where(x => x.Category == ExpressionTokenCategory.StringLiteral).Select(x => x.Value);

            string.Join("|", values).Should().Be(expectedValues, "because an escaped quote or backslash is part of the string, and other backslashes are kept");
            ReadSpans(expression).Should().Be(expectedSpans, "because a string literal's span covers it as it's written");
        }

        [Fact]
        public void ReadToEnd_WithEscapedQuoteInGeneratedName_ShouldIncludeItInTheName()
        {
            const string expression = @"#foreach(@x in $.a) into 'it\'s'";
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var name = reader.ReadToEnd(expression, EvaluationMode.PropertyName).Single(x => x.Category == ExpressionTokenCategory.GeneratedNameIdentifier);
            var span = name.Span ?? new ExpressionSpan(0, 0);

            name.Value.Should().Be("it's", "because an escaped quote is part of the name");
            expression.Substring(span.Start, span.Length).Should().Be(@"it\'s", "because a generated name's span covers it as it's written, without its quotes");
        }
    }
}
