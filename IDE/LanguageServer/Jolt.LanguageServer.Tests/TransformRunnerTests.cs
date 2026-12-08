using Jolt.LanguageServer.Preview;
using Jolt.LanguageServer.Validation;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Jolt.LanguageServer.Tests
{
    public sealed class TransformRunnerTests
    {
        private static TransformResult Run(string transformer, string inputFile, DocumentContext? context = null, ValidationSettings? settings = null) =>
            TransformRunner.Run(transformer, PreviewInput.Parse(inputFile), context ?? DocumentContext.Unknown, settings ?? ValidationSettings.Default);

        private static JsonElement Output(TransformResult result)
        {
            Assert.True(result.Outcome == TransformOutcome.Success, result.Error?.Message);

            return JsonDocument.Parse(result.Output!).RootElement;
        }

        [Fact]
        public void Run_WithComments_TransformsAsWithoutThem()
        {
            var result = Run("// header\n{ /* the name */ \"name\": \"#valueOf($.customer.name)\" }", "{ \"input\": { \"customer\": { \"name\": \"Ada\" } } }");

            Assert.Equal("Ada", Output(result).GetProperty("name").GetString());
        }

        [Fact]
        public void Run_WithCommentsInTheInputFile_UsesItsInputAndMocks()
        {
            const string inputFile = "// The customer to preview with\n{ \"input\": { /* who */ \"customer\": { \"name\": \"Ada\", \"site\": \"https://example.com\" } },\n  \"mocks\": { \"lookupRegion\": { \"returns\": \"EMEA\" /* always */ } } }";
            var context = new DocumentContext(new[] { "lookupRegion" }, null);

            var output = Output(Run("{ \"name\": \"#valueOf($.customer.name)\", \"site\": \"#valueOf($.customer.site)\", \"region\": \"#lookupRegion($.customer.name)\" }", inputFile, context));

            Assert.Equal("Ada", output.GetProperty("name").GetString());
            Assert.Equal("https://example.com", output.GetProperty("site").GetString());
            Assert.Equal("EMEA", output.GetProperty("region").GetString());
        }

        [Fact]
        public void Run_TransformsTheInputDocument()
        {
            var result = Run("{ \"name\": \"#valueOf($.customer.name)\" }", "{ \"input\": { \"customer\": { \"name\": \"Ada\" } } }");

            Assert.Equal("Ada", Output(result).GetProperty("name").GetString());
            Assert.NotNull(result.ElapsedMilliseconds);
        }

        [Fact]
        public void Run_WithMock_ReturnsTheMockedValueForEachCall()
        {
            const string transformer = "{ \"a\": \"#lookupRegion($.country)\", \"b\": \"#lookupRegion('FR')\", \"tags\": \"#tagsFor($.items, @x: @x.id)\" }";
            const string inputFile = "{ \"input\": { \"country\": \"DE\", \"items\": [] }, \"mocks\": { \"lookupRegion\": { \"returns\": \"EMEA\" }, \"tagsFor\": { \"returns\": [\"a\", \"b\"] } } }";

            var output = Output(Run(transformer, inputFile));

            Assert.Equal("EMEA", output.GetProperty("a").GetString());
            Assert.Equal("EMEA", output.GetProperty("b").GetString());
            Assert.Equal(2, output.GetProperty("tags").GetArrayLength());
        }

        [Fact]
        public void Run_WithMockCases_ReturnsTheValueOfTheFirstMatchingCase()
        {
            const string transformer = "{ \"de\": \"#lookupRegion($.country)\", \"us\": \"#lookupRegion('US')\", \"other\": \"#lookupRegion('JP')\" }";
            const string inputFile = @"{
                ""input"": { ""country"": ""DE"" },
                ""mocks"": {
                    ""lookupRegion"": {
                        ""cases"": [
                            { ""args"": [""DE""], ""returns"": ""EMEA"" },
                            { ""args"": [""US""], ""returns"": ""AMER"" },
                            { ""args"": [""US""], ""returns"": ""not this one"" }
                        ],
                        ""returns"": ""Unknown""
                    }
                }
            }";

            var output = Output(Run(transformer, inputFile));

            Assert.Equal("EMEA", output.GetProperty("de").GetString());
            Assert.Equal("AMER", output.GetProperty("us").GetString());
            Assert.Equal("Unknown", output.GetProperty("other").GetString());
        }

        [Fact]
        public void Run_WithMockCases_ComparesArgumentsAsJson()
        {
            // Numbers match by value, objects and arrays by their contents (in any property order), and every
            // argument must match, so a call with a different number of arguments doesn't.
            const string transformer = "{ \"number\": \"#price(2)\", \"object\": \"#price($.item)\", \"array\": \"#price($.tags, true)\", \"extra\": \"#price(2, 3)\", \"none\": \"#price($.missing)\" }";
            const string inputFile = @"{
                ""input"": { ""item"": { ""id"": 7, ""name"": ""pen"" }, ""tags"": [""a"", ""b""] },
                ""mocks"": {
                    ""price"": {
                        ""cases"": [
                            { ""args"": [2.0], ""returns"": ""number"" },
                            { ""args"": [{ ""name"": ""pen"", ""id"": 7 }], ""returns"": ""object"" },
                            { ""args"": [[""a"", ""b""], true], ""returns"": ""array"" },
                            { ""args"": [null], ""returns"": ""none"" }
                        ],
                        ""returns"": ""default""
                    }
                }
            }";

            var output = Output(Run(transformer, inputFile));

            Assert.Equal("number", output.GetProperty("number").GetString());
            Assert.Equal("object", output.GetProperty("object").GetString());
            Assert.Equal("array", output.GetProperty("array").GetString());
            Assert.Equal("default", output.GetProperty("extra").GetString());
            Assert.Equal("none", output.GetProperty("none").GetString());
        }

        [Fact]
        public void Run_WithMockCases_MatchesAnyLambdaArgument()
        {
            const string inputFile = "{ \"input\": { \"items\": [] }, \"mocks\": { \"tagsFor\": { \"cases\": [{ \"args\": [[], null], \"returns\": [\"empty\"] }] } } }";

            var output = Output(Run("{ \"tags\": \"#tagsFor($.items, @x: @x.id)\" }", inputFile));

            Assert.Equal("empty", output.GetProperty("tags")[0].GetString());
        }

        [Fact]
        public void Run_WithNoMatchingMockCase_ReportsTheArgumentsToAddACaseFor()
        {
            const string inputFile = "{ \"input\": { \"country\": \"FR\" }, \"mocks\": { \"lookupRegion\": { \"cases\": [{ \"args\": [\"DE\"], \"returns\": \"EMEA\" }] } } }";

            var result = Run("{ \"a\": \"#lookupRegion($.country, 1)\" }", inputFile);

            Assert.Equal(TransformOutcome.Error, result.Outcome);
            Assert.Contains(new[] { result.Error! }.Concat(result.Error!.InnerErrors), x => x.Message.Contains("\"args\": [\"FR\",1]"));
        }

        [Fact]
        public void Run_WithMockForUnlistedMethod_ValidatesAsKnown()
        {
            // The methods.json files don't list the mocked method, which would otherwise be reported as unknown.
            var context = new DocumentContext(new[] { "other" }, null);

            var output = Output(Run("{ \"a\": \"#lookupRegion()\" }", "{ \"input\": {}, \"mocks\": { \"lookupRegion\": { \"returns\": 1 } } }", context));

            Assert.Equal(1, output.GetProperty("a").GetInt32());
        }

        [Fact]
        public void Run_WithKnownCustomMethodWithoutMock_ReportsTheMissingMock()
        {
            var context = new DocumentContext(new[] { "lookupRegion" }, null);

            var result = Run("{ \"a\": \"#lookupRegion($.country)\" }", "{ \"input\": { \"country\": \"DE\" } }", context);

            Assert.Equal(TransformOutcome.Error, result.Outcome);
            Assert.Contains(new[] { result.Error! }.Concat(result.Error!.InnerErrors), x => x.Message.Contains("'#lookupRegion' has no mock"));
        }

        [Fact]
        public void Run_WithMockForStandardLibraryMethod_WarnsThatItIsIgnored()
        {
            var result = Run("{ \"a\": \"#valueOf($.a)\" }", "{ \"input\": { \"a\": 1 }, \"mocks\": { \"valueOf\": { \"returns\": 2 } } }");

            Assert.Equal(1, Output(result).GetProperty("a").GetInt32());
            Assert.Contains("'valueOf' is ignored", Assert.Single(result.Warnings));
        }

        [Fact]
        public void Run_WithTransformerErrors_IsSkipped()
        {
            var result = Run("{ \"a\": \"@missing + @alsoMissing\" }", "{ \"input\": {} }");

            Assert.Equal(TransformOutcome.Skipped, result.Outcome);
            Assert.Equal(2, result.TransformerErrorCount);
            Assert.Null(result.Output);
        }

        [Fact]
        public void Run_WithRuntimeError_ReportsTheErrorAndItsCode()
        {
            var result = Run("{ \"a\": \"#toInteger($.a)\" }", "{ \"input\": { \"a\": \"not a number\" } }");

            Assert.Equal(TransformOutcome.Error, result.Outcome);
            Assert.NotNull(result.Error);
        }

        [Fact]
        public void Run_WithTestDocument_IsNotSupported()
        {
            var result = Run("{ \"testGroups\": [] }", "{ \"input\": {} }");

            Assert.Equal(TransformOutcome.Error, result.Outcome);
            Assert.Contains("test files", result.Error!.Message);
        }

        [Theory]
        [InlineData("{ \"input\": ", "isn't valid JSON (line 1")]
        [InlineData("[]", "must be an object")]
        [InlineData("{ \"mocks\": {} }", "no \"input\" property")]
        [InlineData("{ \"input\": {}, \"mocks\": [] }", "\"mocks\" property must be an object")]
        [InlineData("{ \"input\": {}, \"mocks\": { \"a\": true } }", "mock for 'a' must be an object with a \"returns\" property")]
        [InlineData("{ \"input\": {}, \"mocks\": { \"a\": {} } }", "mock for 'a' must be an object with a \"returns\" property")]
        [InlineData("{ \"input\": {}, \"mocks\": { \"a\": { \"cases\": {} } } }", "\"cases\" of the mock for 'a' must be an array")]
        [InlineData("{ \"input\": {}, \"mocks\": { \"a\": { \"cases\": [{ \"returns\": 1 }] } } }", "Case 1 of the mock for 'a' must be an object with an \"args\" array")]
        [InlineData("{ \"input\": {}, \"mocks\": { \"a\": { \"cases\": [{ \"args\": [] }] } } }", "Case 1 of the mock for 'a' must be an object with an \"args\" array and a \"returns\"")]
        public void Run_WithInvalidInputFile_ReportsWhy(string inputFile, string expected)
        {
            var result = Run("{ \"a\": 1 }", inputFile);

            Assert.Equal(TransformOutcome.InvalidInput, result.Outcome);
            Assert.Contains(expected, result.Error!.Message);
        }

        [Fact]
        public void Run_WithUnsafeMethod_FollowsTheSetting()
        {
            const string transformer = "{ \"a\": \"#eval('1 + 1')\" }";

            // Validation reports an unsafe method as a warning, so it runs, and Jolt refuses to call it.
            Assert.Equal(TransformOutcome.Error, Run(transformer, "{ \"input\": {} }").Outcome);
            Assert.Equal(2, Output(Run(transformer, "{ \"input\": {} }", settings: new ValidationSettings(true))).GetProperty("a").GetInt32());
        }

        [Fact]
        public void Run_WithCalledTransformer_RunsItWithTheInputFilesMocks()
        {
            // The called transformer has its own custom method, which uses the mock in the caller's input file.
            const string transformer = "{ \"address\": \"#transformWith($.address, 'address')\", \"piped\": \"#valueOf($.address)->#transformWith('address')\" }";
            const string inputFile = "{ \"input\": { \"address\": { \"city\": \"Berlin\", \"country\": \"DE\" } }, \"mocks\": { \"lookupRegion\": { \"cases\": [{ \"args\": [\"DE\"], \"returns\": \"EMEA\" }] } } }";
            var called = new CalledTransformer(
                "address",
                "file:///c%3A/work/parts/address.jolt.json",
                "{ \"town\": \"#valueOf($.city)\", \"region\": \"#lookupRegion($.country)\" }",
                new DocumentContext(new[] { "lookupRegion" }, null));

            var output = Output(TransformRunner.Run(transformer, PreviewInput.Parse(inputFile), new DocumentContext(null, new[] { "address" }), ValidationSettings.Default, new[] { called }));

            Assert.Equal("Berlin", output.GetProperty("address").GetProperty("town").GetString());
            Assert.Equal("EMEA", output.GetProperty("address").GetProperty("region").GetString());
            Assert.Equal("EMEA", output.GetProperty("piped").GetProperty("region").GetString());
        }

        [Fact]
        public void Run_WithCalledTransformerThatCallsAnother_RunsBoth()
        {
            const string transformer = "{ \"a\": \"#transformWith($.a, 'outer')\" }";
            var called = new[]
            {
                new CalledTransformer("outer", "file:///outer.jolt.json", "{ \"b\": \"#transformWith($.b, 'inner')\" }", DocumentContext.Unknown),
                new CalledTransformer("inner", "file:///inner.jolt.json", "{ \"c\": \"#valueOf($.c)\" }", DocumentContext.Unknown),
            };

            var output = Output(TransformRunner.Run(transformer, PreviewInput.Parse("{ \"input\": { \"a\": { \"b\": { \"c\": 3 } } } }"), DocumentContext.Unknown, ValidationSettings.Default, called));

            Assert.Equal(3, output.GetProperty("a").GetProperty("b").GetProperty("c").GetInt32());
        }

        [Fact]
        public void Run_WithCalledTransformerCustomMethodWithoutMock_ReportsTheMissingMock()
        {
            var called = new CalledTransformer("address", "file:///address.jolt.json", "{ \"r\": \"#lookupRegion($.country)\" }", new DocumentContext(new[] { "lookupRegion" }, null));

            var result = TransformRunner.Run("{ \"a\": \"#transformWith($, 'address')\" }", PreviewInput.Parse("{ \"input\": {} }"), DocumentContext.Unknown, ValidationSettings.Default, new[] { called });

            Assert.Equal(TransformOutcome.Error, result.Outcome);
            Assert.Contains(new[] { result.Error! }.Concat(result.Error!.InnerErrors), x => x.Message.Contains("'#lookupRegion' has no mock in this input file"));
        }

        [Fact]
        public void Run_WithCalledTransformerErrors_WarnsAndStillRuns()
        {
            var called = new[]
            {
                new CalledTransformer("broken", "file:///c%3A/work/broken.jolt.json", "{ \"a\": \"#valueOf(\" }", DocumentContext.Unknown),
                new CalledTransformer("test", "file:///c%3A/work/test.jolt.json", "{ \"testGroups\": [] }", DocumentContext.Unknown),
            };

            var result = TransformRunner.Run("{ \"a\": 1 }", PreviewInput.Parse("{ \"input\": {} }"), DocumentContext.Unknown, ValidationSettings.Default, called);

            Assert.Equal(1, Output(result).GetProperty("a").GetInt32());
            Assert.Contains(result.Warnings, x => x.Contains("'broken' (broken.jolt.json) has 1 error"));
            Assert.Contains(result.Warnings, x => x.Contains("'test' is a Jolt test file (test.jolt.json)"));
        }

        [Fact]
        public void Run_WithNamespacedMethods_CallsTheirMocksByEitherName()
        {
            const string transformer = "{ \"a\": \"#acme.trim($.text)\", \"b\": \"#trim($.text)\", \"c\": \"#region($.text)\" }";
            const string inputFile = "{ \"input\": { \"text\": \" x \" }, \"mocks\": { \"acme.trim\": { \"returns\": \"mocked\" }, \"acme.region\": { \"returns\": \"EMEA\" } } }";
            var context = new DocumentContext(new[] { "acme.trim", "acme.region" }, null);

            var output = Output(Run(transformer, inputFile, context));

            Assert.Equal("mocked", output.GetProperty("a").GetString());
            Assert.Equal("x", output.GetProperty("b").GetString());
            Assert.Equal("EMEA", output.GetProperty("c").GetString());
        }
    }
}
