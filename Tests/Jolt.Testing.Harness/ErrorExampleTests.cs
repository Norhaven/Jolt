using Jolt.Exceptions;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jolt.Testing.Harness
{
    /// <summary>
    /// Runs every example in docs/data/error-codes.yaml that has a source and transformer, checking that it raises the
    /// code it documents (as a validation issue or as an exception when transforming), and that its fixed transformer
    /// validates and transforms without any issues. This keeps the error code reference from drifting from the engine.
    /// </summary>
    /// <remarks>
    /// The examples are read from docs/src/generated/error-examples.json, which is generated (and gitignored), so run
    /// `npm run generate` in docs/ before running these tests.
    /// </remarks>
    public abstract class ErrorExampleTests
    {
        private const string ExamplesFileName = "error-examples.json";

        private sealed class ErrorExample
        {
            public string Code { get; set; } = string.Empty;

            public string Name { get; set; } = string.Empty;

            public JsonNode? Source { get; set; }

            public JsonNode? Transformer { get; set; }

            public JsonNode? Fixed { get; set; }
        }

        private static readonly string ExamplesPath = Path.Combine(AppContext.BaseDirectory, ExamplesFileName);

        private static readonly Lazy<IReadOnlyDictionary<string, ErrorExample>> Examples = new Lazy<IReadOnlyDictionary<string, ErrorExample>>(Load);

        public static IEnumerable<object[]> ExampleCodes() => Examples.Value.Keys.Select(x => new object[] { x });

        public static IEnumerable<object[]> FixedExampleCodes() => Examples.Value.Where(x => x.Value.Fixed != null).Select(x => new object[] { x.Key });

        /// <summary>
        /// Creates a transformer, using the JSON library under test.
        /// </summary>
        protected abstract IJsonTransformer<IJsonContext> Create(string transformer);

        [Fact]
        public void ErrorExamples_AreAvailable()
        {
            Assert.True(File.Exists(ExamplesPath), $"{ExamplesFileName} was not found. Run `npm run generate` in docs/ and rebuild the tests.");
            Assert.NotEmpty(Examples.Value);
        }

        [Theory]
        [MemberData(nameof(ExampleCodes))]
        public void ErrorExample_RaisesDocumentedCode(string code)
        {
            var example = Examples.Value[code];
            var expected = Enum.Parse<ExceptionCode>(example.Name);
            var transformer = Create(example.Transformer!.ToJsonString());

            var issues = transformer.Validate().ToList();

            if (issues.Any(x => x.Code == expected))
            {
                return;
            }

            Exception? thrown = null;

            try
            {
                transformer.Transform(example.Source!.ToJsonString());
            }
            catch (Exception ex)
            {
                thrown = ex;
            }

            var raised = ExceptionChain(thrown).OfType<JoltException>().Any(x => x.Code == expected);

            Assert.True(
                raised,
                $"{code} ({example.Name}) was not raised.{Environment.NewLine}" +
                $"Validation issues: {Describe(issues.Select(x => $"{x.Code}: {x.Message}"))}{Environment.NewLine}" +
                $"Exception: {Describe(ExceptionChain(thrown).Select(x => $"{x.GetType().Name} {(x as JoltException)?.Code}: {x.Message}"))}");
        }

        [Theory]
        [MemberData(nameof(FixedExampleCodes))]
        public void ErrorExample_FixedTransformerHasNoIssues(string code)
        {
            var example = Examples.Value[code];
            var transformer = Create(example.Fixed!.ToJsonString());

            var issues = transformer.Validate().ToList();

            Assert.True(issues.Count == 0, $"The fixed example for {code} has validation issues: {Describe(issues.Select(x => $"{x.Code}: {x.Message}"))}");

            var exception = Record.Exception(() => transformer.Transform(example.Source!.ToJsonString()));

            Assert.True(exception is null, $"The fixed example for {code} failed to transform: {Describe(ExceptionChain(exception).Select(x => $"{x.GetType().Name} {(x as JoltException)?.Code}: {x.Message}"))}");
        }

        private static IEnumerable<Exception> ExceptionChain(Exception? exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                yield return current;
            }
        }

        private static string Describe(IEnumerable<string> items)
        {
            var list = items.ToList();

            return list.Count == 0 ? "(none)" : string.Join(" | ", list);
        }

        private static IReadOnlyDictionary<string, ErrorExample> Load()
        {
            if (!File.Exists(ExamplesPath))
            {
                return new Dictionary<string, ErrorExample>();
            }

            var examples = JsonSerializer.Deserialize<List<ErrorExample>>(File.ReadAllText(ExamplesPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return (examples ?? new List<ErrorExample>()).ToDictionary(x => x.Code);
        }
    }
}
