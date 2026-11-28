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
    }
}
