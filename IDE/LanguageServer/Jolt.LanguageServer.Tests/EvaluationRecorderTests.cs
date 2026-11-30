using Jolt.LanguageServer.Preview;
using Jolt.LanguageServer.Validation;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace Jolt.LanguageServer.Tests
{
    /// <summary>
    /// Verifies the intermediate values and times that the preview's run gives when they're asked for, and where they're placed.
    /// </summary>
    public sealed class EvaluationRecorderTests
    {
        private const string TransformerUri = "file:///order.jolt.json";

        private static TransformResult Run(string transformer, string inputFile, IReadOnlyList<CalledTransformer>? called = null, bool includeEvaluations = true) =>
            TransformRunner.Run(transformer, PreviewInput.Parse(inputFile), DocumentContext.Unknown, ValidationSettings.Default, called, includeEvaluations, TransformerUri);

        /// <summary>
        /// Gets the text that a range covers in a document.
        /// </summary>
        private static string TextAt(string text, Protocol.Range range)
        {
            var lines = text.Split('\n');
            var builder = new StringBuilder();

            for (var line = range.Start.Line; line <= range.End.Line; line++)
            {
                var start = line == range.Start.Line ? range.Start.Character : 0;
                var end = line == range.End.Line ? range.End.Character : lines[line].Length;

                builder.Append(lines[line], start, end - start);

                if (line < range.End.Line)
                {
                    builder.Append('\n');
                }
            }

            return builder.ToString();
        }

        private static string Describe(EvaluationSummary x, string text) =>
            $"{x.Kind} '{TextAt(text, x.Range)}' x{x.Count} = {string.Join(" | ", x.Values)}{(x.ErrorCode is null ? string.Empty : $" ! {x.ErrorCode}")}";

        [Fact]
        public void Run_WithEvaluations_PlacesEachExpressionAndItsParts()
        {
            const string transformer = "{\n  \"sum\": \"#valueOf($.a) + 1\",\n  \"text\": \"literal\"\n}";

            var result = Run(transformer, "{ \"input\": { \"a\": 2 } }");

            Assert.Equal(new[]
            {
                "expression '#valueOf($.a) + 1' x1 = 3",
                "operator '#valueOf($.a) + 1' x1 = 3",
                "methodCall '#valueOf($.a)' x1 = 2",
                "path '$.a' x1 = 2"
            }, result.Evaluations!.Select(x => Describe(x, transformer)));
            Assert.All(result.Evaluations!, x => Assert.Equal(TransformerUri, x.Uri));
            Assert.All(result.Evaluations!, x => Assert.True(x.TotalMilliseconds >= x.SelfMilliseconds && x.SelfMilliseconds >= 0));
            Assert.Null(result.EvaluationsTruncated);
        }

        [Fact]
        public void Run_WithEvaluations_MapsPartsThroughEscapeSequences()
        {
            // The method call's "#" is written as a JSON escape sequence (u0023), and so is the slash in the string literal.
            const string transformer = "{ \"s\": \"\\u0023toUpperCase(#valueOf($.a) + 'a\\/b')\" }";

            var result = Run(transformer, "{ \"input\": { \"a\": \"x\" } }");

            Assert.Equal(new[]
            {
                "expression '\\u0023toUpperCase(#valueOf($.a) + 'a\\/b')' x1 = \"XA/B\"",
                "methodCall '\\u0023toUpperCase(#valueOf($.a) + 'a\\/b')' x1 = \"XA/B\"",
                "operator '#valueOf($.a) + 'a\\/b'' x1 = \"xa/b\"",
                "methodCall '#valueOf($.a)' x1 = \"x\"",
                "path '$.a' x1 = \"x\""
            }, result.Evaluations!.Select(x => Describe(x, transformer)));
        }

        [Fact]
        public void Run_WithEvaluations_CombinesALoopTemplatesEvaluations()
        {
            const string transformer = "{ \"#foreach(@i in $.items) into 'out'\": [ { \"v\": \"@i * 10\" } ] }";

            var result = Run(transformer, "{ \"input\": { \"items\": [ 1, 2, 2, 3, 4 ] } }");
            var template = result.Evaluations!.Single(x => x.Kind == "expression" && !x.IsPropertyName);

            Assert.Equal("expression '@i * 10' x5 = 10 | 20 | 30", Describe(template, transformer));
            Assert.True(template.MaxMilliseconds <= template.TotalMilliseconds);

            var loop = result.Evaluations!.Single(x => x.Kind == "methodCall");

            Assert.Equal("methodCall '#foreach(@i in $.items) into 'out'' x1 = [{\"v\":10},{\"v\":20},{\"v\":20},{\"v\":30},{\"v\":40}]", Describe(loop, transformer));
            Assert.True(loop.IsPropertyName);
        }

        [Fact]
        public void Run_WithEvaluations_PlacesThoseOfCalledTransformersInTheirOwnDocuments()
        {
            const string transformer = "{ \"r\": \"#transformWith($.inner, 'doubler')\" }";
            const string doubler = "{ \"d\": \"#valueOf($.n) * 2\" }";
            var called = new[] { new CalledTransformer("doubler", "file:///doubler.jolt.json", doubler, DocumentContext.Unknown) };

            var result = Run(transformer, "{ \"input\": { \"inner\": { \"n\": 4 } } }", called);
            var operation = result.Evaluations!.Single(x => x.Kind == "operator");

            Assert.Equal("file:///doubler.jolt.json", operation.Uri);
            Assert.Equal("operator '#valueOf($.n) * 2' x1 = 8", Describe(operation, doubler));
        }

        [Fact]
        public void Run_WithEvaluations_KeepsThoseBeforeAnError()
        {
            const string transformer = "{ \"r\": \"#valueOf($.a) % 0\" }";

            var result = Run(transformer, "{ \"input\": { \"a\": 7 } }");

            Assert.Equal(TransformOutcome.Error, result.Outcome);
            Assert.Equal(new[]
            {
                "expression '#valueOf($.a) % 0' x1 =  ! JLT587",
                "operator '#valueOf($.a) % 0' x1 =  ! JLT587",
                "methodCall '#valueOf($.a)' x1 = 7",
                "path '$.a' x1 = 7"
            }, result.Evaluations!.Select(x => Describe(x, transformer)));
            Assert.Equal(1, result.Evaluations![0].ErrorCount);
            Assert.Contains("divide by zero", result.Evaluations[0].ErrorMessage);
        }

        [Fact]
        public void Run_WithEvaluations_DescribesTheErrorWithinAMethodCallsError()
        {
            // The loop's template is a string rather than an array or object, which the loop method itself reports.
            const string transformer = "{ \"#foreach(@x in $.items) into 'doubled'\": \"@x * 2\" }";

            var result = Run(transformer, "{ \"input\": { \"items\": [ 1, 2 ] } }");
            var loop = result.Evaluations!.Single(x => x.Kind == "methodCall");

            Assert.Equal("JLT541", loop.ErrorCode);
            Assert.Equal("Call to method 'foreach' caused an exception, check inner exception for details", loop.ErrorMessage);

            var inner = Assert.Single(loop.InnerErrors!);

            Assert.Equal("JLT521", inner.Code);
            Assert.StartsWith("Unable to loop using non-enumerable token", inner.Message);
        }

        [Fact]
        public void Run_WithEvaluations_GivesNoInnerErrorsForAnErrorWithoutAny()
        {
            var result = Run("{ \"r\": \"#valueOf($.a) % 0\" }", "{ \"input\": { \"a\": 7 } }");

            Assert.All(result.Evaluations!.Where(x => x.ErrorCode != null), x => Assert.Null(x.InnerErrors));
        }

        [Fact]
        public void Run_WithEvaluations_CutsLongValuesShort()
        {
            var longText = new string('a', 500);

            var result = Run("{ \"r\": \"#valueOf($.s)\" }", $"{{ \"input\": {{ \"s\": \"{longText}\" }} }}");
            var value = result.Evaluations!.First().Values.Single();

            Assert.Equal(EvaluationRecorder.MaxValueLength, value.Length);
            Assert.EndsWith("…", value);
        }

        [Fact]
        public void Run_WithEvaluations_KeepsAtMostTheLimitOfExpressions()
        {
            var properties = Enumerable.Range(0, EvaluationRecorder.MaxLocations / 2).Select(x => $"\"p{x}\": \"#valueOf($.a)\"");

            var result = Run("{ " + string.Join(", ", properties) + " }", "{ \"input\": { \"a\": 1 } }");

            Assert.Equal(EvaluationRecorder.MaxLocations, result.Evaluations!.Count);
            Assert.True(result.EvaluationsTruncated);
        }

        [Fact]
        public void Run_WithoutEvaluations_GivesNone()
        {
            var result = Run("{ \"r\": \"#valueOf($.a)\" }", "{ \"input\": { \"a\": 1 } }", includeEvaluations: false);

            Assert.Null(result.Evaluations);
            Assert.Null(result.EvaluationsTruncated);
        }
    }
}
