using Jolt.LanguageServer.Mapping;
using Jolt.LanguageServer.Protocol;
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
