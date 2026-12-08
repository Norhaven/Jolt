using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Json.DotNet;
using Jolt.LanguageServer.Mapping;
using Jolt.LanguageServer.Protocol;
using Jolt.LanguageServer.Validation;
using Jolt.Library;
using Jolt.Parsing;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jolt.LanguageServer.Preview
{
    /// <summary>
    /// Runs a transformer against a preview input file. Custom methods aren't available to the language server, so
    /// each one returns the value that the input file's mock gives it for its arguments, and calling one without a
    /// mock is an error.
    /// </summary>
    internal static class TransformRunner
    {
        private const string TestDocumentGroupsProperty = "testGroups";

        /// <summary>
        /// The name that Jolt's evaluation observers give the transformer being run, as opposed to one that it calls.
        /// </summary>
        private const string RootTransformerName = "Root";

        // Output is shown to a person, so keep quotes, apostrophes and non-ASCII text readable rather than escaped.
        private static readonly JsonSerializerOptions _outputJson = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        // Only used to find out whether a name belongs to the standard library, which only reads from it.
        private static readonly Lazy<MethodReferenceResolver> _standardLibrary =
            new Lazy<MethodReferenceResolver>(() => new MethodReferenceResolver(new MessageProvider(JoltOptions.Default)));

        public static TransformResult Run(string transformerText, PreviewInput input, DocumentContext context, ValidationSettings settings, IReadOnlyList<CalledTransformer>? calledTransformers = null, bool includeEvaluations = false, string transformerUri = "")
        {
            var result = new TransformResult();
            var called = calledTransformers ?? Array.Empty<CalledTransformer>();
            var originalText = transformerText;

            // Comments (in .jolt.jsonc transformers) are blanked out, since the Jolt library in use may not skip them.
            transformerText = JsonComments.Blank(transformerText);

            if (input.Error != null || input.Source is null)
            {
                result.Outcome = TransformOutcome.InvalidInput;
                result.Error = new TransformError { Message = input.Error ?? "The input file can't be read." };

                return result;
            }

            if (IsTestDocument(transformerText))
            {
                result.Outcome = TransformOutcome.Error;
                result.Error = new TransformError { Message = "Jolt test files contain a transformer in each test, so they can't be previewed." };

                return result;
            }

            var standardLibraryMocks = input.Mocks.Keys.Where(IsStandardLibraryMethod).ToHashSet(StringComparer.Ordinal);
            var mocks = input.Mocks.Where(x => !standardLibraryMocks.Contains(x.Key)).ToList();

            foreach (var name in standardLibraryMocks.OrderBy(x => x, StringComparer.Ordinal))
            {
                result.Warnings.Add($"The mock for '{name}' is ignored, since '#{name}' is a standard library method, and Jolt doesn't allow registering a custom method with the same name (JLT589).");
            }

            // A mocked method is available to the transformer even when no methods.json file lists it.
            var externalMethods = context.ExternalMethods?.Union(mocks.Select(x => x.Key), StringComparer.Ordinal).ToArray();
            var validationContext = new DocumentContext(externalMethods, context.Transformers);
            var errorCount = DocumentValidator.Validate(transformerText, validationContext, settings).Count(x => x.Severity == DiagnosticSeverity.Error);

            if (errorCount > 0)
            {
                result.Outcome = TransformOutcome.Skipped;
                result.TransformerErrorCount = errorCount;

                return result;
            }

            var transformers = GetRegistrations(called, input, mocks.Select(x => x.Key), settings, result.Warnings);

            // A called transformer may use custom methods of its own, which also need a mock, as it runs with this input.
            var customMethods = (context.ExternalMethods ?? Array.Empty<string>())
                .Concat(called.SelectMany(x => x.Context.ExternalMethods ?? Array.Empty<string>()));

            var registrations = mocks
                .Select(x => CreateRegistration(x.Key, new Func<object?[], object?>(new MockedMethod(x.Value).Invoke)))
                .Concat(customMethods
                    .Where(x => !input.Mocks.ContainsKey(x) && !IsStandardLibraryMethod(x))
                    .Distinct(StringComparer.Ordinal)
                    .Select(x => CreateRegistration(x, new Func<object?[], object?>(new UnmockedMethod(x).Invoke))))
                .ToList();

            var options = settings.AllowUnsafeMethods ? JoltOptions.Default.WithUnsafeAllowed() : JoltOptions.Default;
            var recorder = includeEvaluations ? new EvaluationRecorder() : null;

            if (recorder != null)
            {
                options.WithEvaluationObserver(recorder);
            }

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var transformer = CreateTransformer(transformerText, registrations, transformers, options);
                var output = transformer.Transform(input.Source);

                result.Output = FormatOutput(output);
            }
            catch (Exception ex)
            {
                result.Outcome = TransformOutcome.Error;
                result.Error = ToTransformError(ex);
            }

            result.ElapsedMilliseconds = stopwatch.Elapsed.TotalMilliseconds;

            if (recorder != null)
            {
                // What ran before an error is kept too, since it shows how far the run got.
                var documents = new Dictionary<string, (string Uri, string Text)>(StringComparer.Ordinal)
                {
                    [RootTransformerName] = (transformerUri, originalText)
                };

                foreach (var transformer in called)
                {
                    documents.TryAdd(transformer.Name, (transformer.Uri, transformer.Text));
                }

                (result.Evaluations, var isTruncated) = recorder.GetEvaluations(documents);
                result.EvaluationsTruncated = isTruncated ? true : (bool?)null;
            }

            return result;
        }

        /// <summary>
        /// Gets the registrations of the transformers that #transformWith calls, noting those that can't be run
        /// properly. The first file found for a name is used, as Jolt calls a transformer by its name alone.
        /// </summary>
        private static List<TransformerRegistration> GetRegistrations(IReadOnlyList<CalledTransformer> called, PreviewInput input, IEnumerable<string> mockedMethods, ValidationSettings settings, List<string> warnings)
        {
            var registrations = new List<TransformerRegistration>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            var mocked = mockedMethods.ToArray();

            foreach (var transformer in called)
            {
                if (!names.Add(transformer.Name))
                {
                    continue;
                }

                var file = GetFileName(transformer.Uri);
                var text = JsonComments.Blank(transformer.Text);

                if (IsTestDocument(text))
                {
                    warnings.Add($"'{transformer.Name}' is a Jolt test file ({file}), so #transformWith calls to it fail in the preview.");

                    continue;
                }

                var externalMethods = transformer.Context.ExternalMethods?.Union(mocked, StringComparer.Ordinal).ToArray();
                var errorCount = DocumentValidator.Validate(text, new DocumentContext(externalMethods, transformer.Context.Transformers), settings)
                    .Count(x => x.Severity == DiagnosticSeverity.Error);

                if (errorCount > 0)
                {
                    warnings.Add($"The transformer '{transformer.Name}' ({file}) has {errorCount} {(errorCount == 1 ? "error" : "errors")}, so #transformWith calls to it may fail.");
                }

                registrations.Add(new TransformerRegistration(transformer.Name, text));
            }

            return registrations;
        }

        /// <summary>
        /// Creates a transformer as <see cref="JoltJsonTransformer.DefaultWith(string, object?, IEnumerable{MethodRegistration}?, JoltOptions?)"/>
        /// does, which doesn't register transformers for #transformWith.
        /// </summary>
        private static JoltJsonTransformer CreateTransformer(string transformerText, IEnumerable<MethodRegistration> methods, IEnumerable<TransformerRegistration> transformers, JoltOptions options)
        {
            var messageProvider = new MessageProvider(options);
            var context = new JoltContext(
                transformerText,
                new ExpressionParser(),
                new ExpressionEvaluator(options),
                new TokenReader(messageProvider),
                new JsonTokenReader(),
                new JsonPathQueryPathProvider(),
                new MethodReferenceResolver(messageProvider),
                messageProvider,
                new ErrorHandler(options),
                null);

            context.RegisterAllMethods(methods);
            context.RegisterAllTransformers(transformers);

            return new JoltJsonTransformer(context);
        }

        private static string GetFileName(string uri) =>
            System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed)
                ? System.IO.Path.GetFileName(System.Uri.UnescapeDataString(parsed.AbsolutePath))
                : uri;

        /// <summary>
        /// Creates the registration of a stand-in for a custom method, given its name, which is qualified by its namespace
        /// when it's in one (e.g. "acme.reverse"), so that it's in the same namespace as the method itself.
        /// </summary>
        private static MethodRegistration CreateRegistration(string name, Delegate method)
        {
            var separator = name.LastIndexOf('.');

            if (separator <= 0 || separator == name.Length - 1)
            {
                return MethodRegistration.FromDelegate(name, method);
            }

            try
            {
                return CreateNamespacedRegistration(name.Substring(0, separator), name.Substring(separator + 1), method);
            }
            catch (MissingMethodException)
            {
                // A library from before namespaces has no qualified names to call it by, so it's registered by its whole name.
                return MethodRegistration.FromDelegate(name, method);
            }
        }

        // Kept apart, so that a library from before namespaces only fails when this is called, rather than when the caller is.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static MethodRegistration CreateNamespacedRegistration(string @namespace, string name, Delegate method) =>
            MethodRegistration.FromDelegate(name, method).WithNamespace(@namespace);

        private static bool IsStandardLibraryMethod(string name) => _standardLibrary.Value.GetMethod(name)?.IsSystemMethod == true;

        private static bool IsTestDocument(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);

                return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(TestDocumentGroupsProperty, out _);
            }
            catch (JsonException)
            {
                // Validation reports invalid JSON.
                return false;
            }
        }

        private static string? FormatOutput(string? output)
        {
            if (output is null)
            {
                return null;
            }

            try
            {
                return JsonNode.Parse(output)?.ToJsonString(_outputJson) ?? "null";
            }
            catch (JsonException)
            {
                return output;
            }
        }

        /// <summary>
        /// Describes an exception along with the inner exceptions beneath it, since the outer one (e.g. "check inner
        /// exception for details") often hides the actual cause.
        /// </summary>
        private static TransformError ToTransformError(Exception exception)
        {
            var errors = TransformError.Describe(exception);

            var outermost = errors[0];
            outermost.InnerErrors.AddRange(errors.Skip(1));

            return outermost;
        }

        private sealed class MockedMethod
        {
            private readonly PreviewMock _mock;

            public MockedMethod(PreviewMock mock)
            {
                _mock = mock;
            }

            // A params array accepts the arguments of any call, lambdas included, which are never called. A new token
            // is returned for each call, since a token can only be placed in one location of the output.
            public object? Invoke(params object?[] arguments) => JsonToken.Parse(_mock.GetReturnsFor(arguments));
        }

        private sealed class UnmockedMethod
        {
            private readonly string _name;

            public UnmockedMethod(string name)
            {
                _name = name;
            }

            public object? Invoke(params object?[] arguments) =>
                throw new MissingMockException($"The custom method '#{_name}' has no mock in this input file, so it can't be called in the preview. Add \"{_name}\": {{ \"returns\": ... }} to the input file's \"mocks\".");
        }
    }

    /// <summary>
    /// A transformer that #transformWith calls by name, with the custom methods and transformers available to it.
    /// </summary>
    internal sealed class CalledTransformer
    {
        public CalledTransformer(string name, string uri, string text, DocumentContext context)
        {
            Name = name;
            Uri = uri;
            Text = text;
            Context = context;
        }

        public string Name { get; }

        public string Uri { get; }

        public string Text { get; }

        public DocumentContext Context { get; }
    }

    internal sealed class MissingMockException : Exception
    {
        public MissingMockException(string message)
            : base(message)
        {
        }
    }
}
