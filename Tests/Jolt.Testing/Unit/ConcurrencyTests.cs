using Jolt.Evaluation;
using Jolt.Library;
using Jolt.Structure;
using Jolt.Testing.Assertions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Jolt.Testing.Unit
{
    /// <summary>
    /// A transformer may be shared and used from several threads at once, as long as execution tracing and evaluation
    /// observers (which are for diagnosing one transformation at a time) aren't enabled.
    /// </summary>
    public abstract class ConcurrencyTests
    {
        private const int ThreadCount = 16;
        private const int TransformCount = 480;

        // Many method calls in each transformation, including lambdas, loops, a match block and a called transformer, so
        // that what each call does is interleaved with those of the transformations on other threads.
        private const string Transformer = @"{
            ""name"": ""#valueOf($.name)->#toUpperCase()->#padEnd(12, '.')"",
            ""total"": ""#sum(#select($.items, @x: @x.price * @x.qty))"",
            ""expensive"": ""#count($.items, @x: @x.price > 5)"",
            ""tags"": ""#joinWith(#where($.tags, @t: #isRegexMatch(@t, /^[a-z]{2,}\\d*$/)), ',')"",
            ""shouted"": ""#acme.shout($.name)"",
            ""#foreach(@i in $.items) into 'lines'"": {
                ""sku"": ""#padStart(@i.sku, 6, '0')"",
                ""size"": ""#transformWith(@i, 'size')""
            },
            ""#match($.name as @x) into 'kind'"": [
                { ""#is(/^name1\\d$/)"": ""'teen'"" },
                { ""#is(@n) && #given(#length(@n) > 6)"": ""'Long {@n}'"" },
                { ""#default()"": ""'short'"" }
            ]
        }";

        private const string SizeTransformer = @"{ ""label"": ""#if($.qty > 2, 'large', 'small')"", ""qty"": ""#valueOf($.qty)"" }";

        public static IEnumerable<object[]> GetTestTypes()
        {
            yield return new object[] { TestType.DotNet };
            yield return new object[] { TestType.Newtonsoft };
        }

        protected abstract IJsonContext CreateContext(TestType testType, JoltOptions options);

        private IJsonTransformer<IJsonContext> CreateTransformer(TestType testType, JoltOptions options) => CreateTransformer(testType, options, out _);

        private IJsonTransformer<IJsonContext> CreateTransformer(TestType testType, JoltOptions options, out IJsonContext context)
        {
            context = CreateContext(testType, options)
                .UseTransformer(Transformer)
                .RegisterMethod(MethodRegistration.FromDelegate("shout", new Func<string, string>(x => x.ToUpperInvariant() + "!")).WithNamespace("acme"))
                .RegisterTransformer(new TransformerRegistration("size", SizeTransformer));

            return new JoltTransformer<IJsonContext>(context);
        }

        private static string Source(int i) =>
            $"{{ \"name\": \"name{i}\", \"tags\": [\"a\", \"bb{i}\", \"cc\", \"D\"], \"items\": [" +
            string.Join(", ", Enumerable.Range(0, 6).Select(n => $"{{ \"sku\": \"{i}-{n}\", \"price\": {(i + n) % 10}, \"qty\": {n % 4} }}")) +
            "] }";

        /// <summary>
        /// Transforms each source with the transformer on several threads at once, returning the transformations that
        /// failed or gave other output than expected.
        /// </summary>
        private static string[] TransformFromManyThreads(IJsonTransformer<IJsonContext> transformer, string[] expected)
        {
            var failures = new ConcurrentQueue<string>();

            using (var start = new Barrier(ThreadCount))
            {
                var threads = Enumerable.Range(0, ThreadCount).Select(thread => new Thread(() =>
                {
                    // Starting together makes the transformations overlap as much as possible.
                    start.SignalAndWait();

                    for (var i = thread; i < expected.Length; i += ThreadCount)
                    {
                        try
                        {
                            var actual = transformer.Transform(Source(i));

                            if (actual != expected[i])
                            {
                                failures.Enqueue($"Transform {i} gave '{actual}' rather than '{expected[i]}'");
                            }
                        }
                        catch (Exception ex)
                        {
                            failures.Enqueue($"Transform {i} failed: {ex}");
                        }
                    }
                })).ToArray();

                foreach (var thread in threads)
                {
                    thread.Start();
                }

                foreach (var thread in threads)
                {
                    thread.Join();
                }
            }

            return failures.ToArray();
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithSharedTransformerFromManyThreads_ShouldGiveSameOutputAsOneAtATime(TestType testType)
        {
            var shared = CreateTransformer(testType, JoltOptions.Default);
            var expected = Enumerable.Range(0, TransformCount).Select(i => shared.Transform(Source(i))).ToArray();
            var failures = TransformFromManyThreads(shared, expected);

            failures.FirstOrDefault().Should().BeNull("because a transformer can be used from several threads at once");
            expected.Distinct().Count().Should().Be(TransformCount, "because each source gives its own output, so outputs mixed between transformations would be noticed");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithSharedTracedTransformerFromManyThreads_ShouldTraceEachTransformationAsOneAtATime(TestType testType)
        {
            var oneAtATime = CreateTransformer(testType, JoltOptions.Default.WithExecutionTracing(), out var oneAtATimeContext);
            var expected = Enumerable.Range(0, TransformCount).Select(i => oneAtATime.Transform(Source(i))).ToArray();

            var shared = CreateTransformer(testType, JoltOptions.Default.WithExecutionTracing(), out var sharedContext);
            var failures = TransformFromManyThreads(shared, expected);

            failures.FirstOrDefault().Should().BeNull("because a transformer with tracing can be used from several threads at once");

            // Each method call's scope is within those of the calls that it was made from in the same transformation, so the
            // entries are the same as when the transformations ran one at a time, other than their times.
            var expectedTraces = DescribeTraces(oneAtATimeContext.MessageProvider.ExecutionTraces);
            var actualTraces = DescribeTraces(sharedContext.MessageProvider.ExecutionTraces);

            actualTraces.Length.Should().Be(expectedTraces.Length, "because every method call is traced once");
            actualTraces.SequenceEqual(expectedTraces).Should().Be(true, "because each trace entry is within the scopes of its own transformation");
            sharedContext.MessageProvider.CurrentScope.Should().BeNull("because each transformation closes its own scopes");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithSharedObservedTransformerFromManyThreads_ShouldObserveEachTransformationAsOneAtATime(TestType testType)
        {
            var oneAtATimeObserver = new RecordingObserver();
            var oneAtATime = CreateTransformer(testType, JoltOptions.Default.WithEvaluationObserver(oneAtATimeObserver));
            var expected = Enumerable.Range(0, TransformCount).Select(i => oneAtATime.Transform(Source(i))).ToArray();

            var sharedObserver = new RecordingObserver();
            var shared = CreateTransformer(testType, JoltOptions.Default.WithEvaluationObserver(sharedObserver));
            var failures = TransformFromManyThreads(shared, expected);

            failures.FirstOrDefault().Should().BeNull("because a transformer with an observer can be used from several threads at once");

            // Each observation is placed by the JSON string that its own transformation was evaluating, so they're the same
            // as when the transformations ran one at a time, other than their times.
            var expectedObservations = oneAtATimeObserver.Describe();
            var actualObservations = sharedObserver.Describe();

            actualObservations.Length.Should().Be(expectedObservations.Length, "because every part of every expression is observed once");
            actualObservations.SequenceEqual(expectedObservations).Should().Be(true, "because each observation is placed within its own transformation");
        }

        private static string[] DescribeTraces(ExecutionTraceEntry[] traces)
        {
            string Describe(ExecutionTraceEntry entry) =>
                $"{entry.TransformerName} {string.Join(" ", entry.Checkpoints.Select(x => x.Name))} [{string.Join(", ", entry.ChildEntries.Select(Describe))}]";

            return traces.Select(Describe).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }

        private sealed class RecordingObserver : IEvaluationObserver
        {
            private readonly ConcurrentQueue<EvaluationObservation> _observations = new ConcurrentQueue<EvaluationObservation>();

            public void OnEvaluated(EvaluationObservation observation) => _observations.Enqueue(observation);

            public string[] Describe() => _observations
                .Select(x => $"{x.TransformerName} {string.Join("/", x.PathSegments)} {x.IsPropertyName} {x.Span?.Start}:{x.Span?.Length} {x.Kind} {x.Value} {x.Error?.Message}")
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public async Task TransformLinesAsync_WithSharedTransformerFromManyTasks_ShouldGiveSameOutputAsOneAtATime(TestType testType)
        {
            var shared = CreateTransformer(testType, JoltOptions.Default);
            var lines = Enumerable.Range(0, 40).Select(i => Source(i).Replace("\n", " ")).ToArray();

            async Task<string> TransformAll()
            {
                using (var input = new System.IO.StringReader(string.Join("\n", lines)))
                using (var output = new System.IO.StringWriter())
                {
                    await shared.TransformLinesAsync(input, output);

                    return output.ToString();
                }
            }

            var expected = await TransformAll();
            var results = await Task.WhenAll(Enumerable.Range(0, ThreadCount).Select(_ => Task.Run(TransformAll)));

            results.All(x => x == expected).Should().Be(true, "because a transformer can stream from several tasks at once");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithoutExecutionTracing_ShouldKeepNoTraceScopesOrTraces(TestType testType)
        {
            var context = CreateContext(testType, JoltOptions.Default).UseTransformer("{ \"a\": \"#toUpperCase(#trim($.a))\" }");

            new JoltTransformer<IJsonContext>(context).Transform("{ \"a\": \" x \" }");

            context.MessageProvider.CurrentScope.Should().BeNull("because trace scopes are only opened when tracing is enabled");
            context.MessageProvider.ExecutionTraces.Length.Should().Be(0, "because nothing is traced when tracing isn't enabled");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithExecutionTracing_ShouldTraceEachMethodCall(TestType testType)
        {
            var context = CreateContext(testType, JoltOptions.Default.WithExecutionTracing()).UseTransformer("{ \"a\": \"#toUpperCase(#trim($.a))\" }");

            new JoltTransformer<IJsonContext>(context).Transform("{ \"a\": \" x \" }");

            context.MessageProvider.CurrentScope.Should().BeNull("because each method call's scope is closed when it returns");
            context.MessageProvider.ExecutionTraces.Length.Should().Be(2, "because both method calls are traced");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void TakeExecutionTraces_ShouldGiveTheTracesSinceTheyWereLastTakenAndClearThem(TestType testType)
        {
            var context = CreateContext(testType, JoltOptions.Default.WithExecutionTracing()).UseTransformer("{ \"a\": \"#toUpperCase(#trim($.a))\" }");
            var transformer = new JoltTransformer<IJsonContext>(context);

            transformer.Transform("{ \"a\": \" x \" }");

            var first = context.MessageProvider.TakeExecutionTraces();

            first.Length.Should().Be(2, "because both method calls of the first transformation are traced");
            context.MessageProvider.ExecutionTraces.Length.Should().Be(0, "because taking the traces clears them");
            context.MessageProvider.TakeExecutionTraces().Length.Should().Be(0, "because nothing has been traced since they were taken");

            transformer.Transform("{ \"a\": \" y \" }");

            var second = context.MessageProvider.TakeExecutionTraces();

            second.Length.Should().Be(2, "because only the second transformation's method calls have been traced since");
            second.Any(x => first.Contains(x)).Should().Be(false, "because the traces that were taken aren't given again");
            second.Any(x => x.ToString().Contains("'y'")).Should().Be(true, "because they're the second transformation's traces");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void TakeExecutionTraces_WhileSharedTracedTransformerIsUsedFromManyThreads_ShouldGiveEachTraceOnce(TestType testType)
        {
            var oneAtATime = CreateTransformer(testType, JoltOptions.Default.WithExecutionTracing(), out var oneAtATimeContext);
            var expected = Enumerable.Range(0, TransformCount).Select(i => oneAtATime.Transform(Source(i))).ToArray();

            var shared = CreateTransformer(testType, JoltOptions.Default.WithExecutionTracing(), out var sharedContext);
            var taken = new List<ExecutionTraceEntry>();
            var isTransforming = true;

            var taker = new Thread(() =>
            {
                while (Volatile.Read(ref isTransforming))
                {
                    taken.AddRange(sharedContext.MessageProvider.TakeExecutionTraces());
                }
            });

            taker.Start();

            var failures = TransformFromManyThreads(shared, expected);

            Volatile.Write(ref isTransforming, false);
            taker.Join();
            taken.AddRange(sharedContext.MessageProvider.TakeExecutionTraces());

            failures.FirstOrDefault().Should().BeNull("because a traced transformer can be used from several threads while its traces are taken");
            taken.Distinct().Count().Should().Be(taken.Count, "because each trace is taken once");
            DescribeTraces(taken.ToArray()).SequenceEqual(DescribeTraces(oneAtATimeContext.MessageProvider.ExecutionTraces)).Should().Be(true, "because every trace is taken, whenever it was recorded");
        }
    }
}
