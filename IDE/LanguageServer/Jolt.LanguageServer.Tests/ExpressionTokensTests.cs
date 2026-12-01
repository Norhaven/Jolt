using Jolt.LanguageServer.Mapping;
using Jolt.LanguageServer.Protocol;
using Jolt.Parsing;
using System.Linq;
using Xunit;

namespace Jolt.LanguageServer.Tests
{
    public sealed class ExpressionTokensTests
    {
        /// <summary>
        /// Reads the string at the marker (¦) in the transformer, as each token's category and document text.
        /// </summary>
        private static (ExpressionTokensResult? Result, string Text) Read(string transformerWithMarker)
        {
            var offset = transformerWithMarker.IndexOf('¦');
            var text = transformerWithMarker.Replace("¦", string.Empty);

            return (ExpressionTokens.Read(text, offset), text);
        }

        private static string[] Describe(ExpressionTokensResult result, string text) =>
            result.Tokens.Select(x => $"{x.Category} {text.Substring(x.Start, x.End - x.Start)}").ToArray();

        [Theory]
        // Older libraries' spans, which leave out the operator (or are empty, for a range), and the previous token's end.
        [InlineData("#trim(@x)->#toUpperCase()", ExpressionTokenCategory.StartOfPipedMethodCall, "#", 11, 1, 9, 9, 12)]
        [InlineData("@x?->#trim()", ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall, "#", 5, 1, 2, 2, 6)]
        [InlineData("@x.a.b", ExpressionTokenCategory.PropertyDereference, "a", 3, 1, 2, 2, 4)]
        [InlineData("@x?.a?.b", ExpressionTokenCategory.NullSafePropertyDereference, "a", 3, 3, 2, 2, 5)]
        [InlineData("@x?.a?.b", ExpressionTokenCategory.NullSafePropertyDereference, "b", 7, 1, 5, 5, 8)]
        [InlineData("@y[1..3]", ExpressionTokenCategory.RangeExpressionOperator, "..", 6, 0, 4, 4, 6)]
        // Newer libraries' spans, which already cover the operator.
        [InlineData("#trim(@x)->#toUpperCase()", ExpressionTokenCategory.StartOfPipedMethodCall, "#", 9, 3, 9, 9, 12)]
        [InlineData("#a() -> #b()", ExpressionTokenCategory.StartOfPipedMethodCall, "#", 5, 4, 4, 5, 9)]
        [InlineData("@x?->#trim()", ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall, "#", 2, 4, 2, 2, 6)]
        [InlineData("@x.a.b", ExpressionTokenCategory.PropertyDereference, "a", 2, 2, 2, 2, 4)]
        [InlineData("@x?.a?.b", ExpressionTokenCategory.NullSafePropertyDereference, "a", 2, 3, 2, 2, 5)]
        [InlineData("@x?.a?.b", ExpressionTokenCategory.NullSafePropertyDereference, "b", 5, 3, 5, 5, 8)]
        [InlineData("@y[1..3]", ExpressionTokenCategory.RangeExpressionOperator, "..", 4, 2, 4, 4, 6)]
        public void Adjust_CoversTheOperatorBeforeAToken(string expression, ExpressionTokenCategory category, string value, int start, int length, int cursor, int expectedStart, int expectedEnd)
        {
            var token = new ExpressionToken(value, category);

            Assert.Equal((expectedStart, expectedEnd), ExpressionTokens.Adjust(expression, token, new ExpressionSpan(start, length), cursor));
        }

        [Fact]
        public void Read_GivesJoltsTokensWithTheirDocumentText()
        {
            var (result, text) = Read("{ \"a\": \"#tr¦im(@x)->#toUpperCase() + 1\" }");

            Assert.NotNull(result);
            Assert.Equal(text.IndexOf("#trim"), result!.Start);
            Assert.Equal(text.LastIndexOf('"'), result.End);
            Assert.False(result.IsPropertyName);
            Assert.True(result.IsExpression);
            Assert.Null(result.Error);
            Assert.Equal(new[]
            {
                "StartOfMethodCall #", "Identifier trim", "StartOfMethodParameters (", "RangeVariable @x", "CloseParenthesesGroup )",
                "StartOfPipedMethodCall ->#", "Identifier toUpperCase", "StartOfMethodParameters (", "CloseParenthesesGroup )",
                "Addition +", "NumericLiteral 1",
            }, Describe(result, text));
        }

        [Fact]
        public void Read_IncludesTheOperatorBeforeAPipeOrADereference()
        {
            var (result, text) = Read("{ \"a\": \"@x?.a?.b?->#t¦rim()\", \"b\": \"@y[1..]\" }");

            Assert.Equal(new[]
            {
                "NullSafeRangeVariableDereference @x", "NullSafePropertyDereference ?.a", "NullSafePropertyDereference ?.b",
                "StartOfNullConditionalPipedMethodCall ?->#", "Identifier trim", "StartOfMethodParameters (", "CloseParenthesesGroup )",
            }, Describe(result!, text));

            var (range, rangeText) = Read("{ \"b\": \"@y[1¦..]\" }");

            Assert.Contains("RangeExpressionOperator ..", Describe(range!, rangeText));
        }

        [Fact]
        public void Read_MapsSpansPastEscapeSequences()
        {
            // é and \" each take several characters of the document, but are one character to Jolt.
            var (result, text) = Read("{ \"a\": \"#concat('caf\\u00e9', '\\\"q\\\"')->#len¦gth()\" }");

            Assert.Equal(new[]
            {
                "StartOfMethodCall #", "Identifier concat", "StartOfMethodParameters (", "StringLiteral 'caf\\u00e9'", "ParameterSeparator ,",
                "StringLiteral '\\\"q\\\"'", "CloseParenthesesGroup )", "StartOfPipedMethodCall ->#", "Identifier length",
                "StartOfMethodParameters (", "CloseParenthesesGroup )",
            }, Describe(result!, text));
        }

        [Fact]
        public void Read_KeepsADoubledQuoteWithinItsStringLiteral()
        {
            // The document has "''", which Jolt reads as a quote within the literal, and "\\", a backslash that's text.
            var (result, text) = Read("{ \"a\": \"#tr¦im('it''s', 'C:\\\\')\" }");

            Assert.Null(result!.Error);
            Assert.Equal(new[]
            {
                "StartOfMethodCall #", "Identifier trim", "StartOfMethodParameters (", "StringLiteral 'it''s'", "ParameterSeparator ,",
                "StringLiteral 'C:\\\\'", "CloseParenthesesGroup )",
            }, Describe(result, text));
        }

        [Fact]
        public void Read_ReadsAPropertyNameAsOne()
        {
            var (result, text) = Read("{ \"#foreach(@x in $.a) in¦to 'b'\": [] }");

            Assert.True(result!.IsPropertyName);
            Assert.Equal(new[]
            {
                "StartOfMethodCall #", "Identifier foreach", "StartOfMethodParameters (", "RangeVariable @x", "In in", "PathLiteral $.a",
                "CloseParenthesesGroup )", "Into into", "GeneratedNameIdentifier b",
            }, Describe(result, text));
        }

        [Fact]
        public void Read_GivesTheTokensBeforeAnInvalidPart()
        {
            // Jolt requires a "#" after a pipe.
            var (result, text) = Read("{ \"a\": \"@x->tr¦im()\" }");

            Assert.NotNull(result!.Error);
            Assert.Equal(new[] { "RangeVariable @x" }, Describe(result, text));
            Assert.Contains("piped method call", result.Error!.Message);
        }

        [Theory]
        [InlineData("{ \"a\": 1¦2 }")]
        [InlineData("{ \"a\": ¦\"x\" }")]
        [InlineData("{ \"a\": \"#tr¦im(\" ")]
        public void Read_WithoutAString_GivesNothing(string transformer)
        {
            Assert.Null(Read(transformer).Result);
        }

        [Fact]
        public void Read_SaysWhetherAStringIsAnExpression()
        {
            Assert.False(Read("{ \"a\": \"$.pa¦th\" }").Result!.IsExpression);
            Assert.True(Read("{ \"a\": \"#valueOf($.pa¦th)\" }").Result!.IsExpression);
        }
    }
}
