using Jolt.Evaluation;
using Jolt.Library;
using Jolt.Structure;
using Jolt.Testing.Assertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Jolt.Testing.Unit
{
    /// <summary>
    /// Verifies what an evaluation observer is given: each expression and its parts, where they're written in the
    /// transformer (even within a loop's template, which is copied for each item), what they evaluated to, and their times.
    /// </summary>
    public abstract class EvaluationObserverTests
    {
        public static IEnumerable<object[]> GetTestTypes()
        {
            yield return new object[] { TestType.DotNet };
            yield return new object[] { TestType.Newtonsoft };
        }

        protected abstract IJsonContext CreateContext(TestType testType, JoltOptions options);

        private sealed class Recorder : IEvaluationObserver
        {
            public List<EvaluationObservation> Observations { get; } = new List<EvaluationObservation>();

            public void OnEvaluated(EvaluationObservation observation) => Observations.Add(observation);
        }

        private List<EvaluationObservation> Observe(TestType testType, string source, string transformer, params TransformerRegistration[] transformers)
        {
            var recorder = new Recorder();
            var context = CreateContext(testType, JoltOptions.Default.WithEvaluationObserver(recorder))
                .UseTransformer(transformer)
                .RegisterAllTransformers(transformers);

            new JoltTransformer<IJsonContext>(context).Transform(source);

            return recorder.Observations;
        }

        /// <summary>
        /// Describes an observation as "path kind 'text' = value", where the text is the part of the transformer's JSON
        /// string that its span covers, so that tests show where each observation would be shown.
        /// </summary>
        private static string Describe(EvaluationObservation observation, params string[] transformers)
        {
            var path = "$" + string.Concat(observation.PathSegments.Select(x => x is int index ? $"[{index}]" : $".{x}"));
            var text = observation.Span.HasValue ? $" '{GetSpanText(observation, transformers)}'" : string.Empty;
            var value = observation.Error != null ? $"! {observation.ErrorCode}" : $"= {Format(observation.Value)}";

            return $"{observation.TransformerName} {path}{(observation.IsPropertyName ? " (name)" : string.Empty)} {observation.Kind}{text} {value}";
        }

        private static string GetSpanText(EvaluationObservation observation, string[] transformers)
        {
            var transformer = observation.TransformerName == "Root" ? transformers[0] : transformers[1];
            JToken current = JToken.Parse(transformer);
            string name = null;

            foreach (var segment in observation.PathSegments)
            {
                if (segment is int index)
                {
                    current = current[index];
                }
                else
                {
                    name = (string)segment;
                    current = ((JObject)current).Property(name).Value;
                }
            }

            var text = observation.IsPropertyName ? name : (string)current;
            var span = observation.Span.Value;

            return span.End <= text.Length ? text.Substring(span.Start, span.Length) : $"<span {span} is outside '{text}'>";
        }

        private static string Format(object value)
        {
            if (value is null)
            {
                return "null";
            }

            if (value is IJsonValue jsonValue)
            {
                value = jsonValue.ToTypeOf<object>();
            }
            else if (value is IJsonToken token)
            {
                return JToken.Parse(token.ToString()).ToString(Formatting.None);
            }

            return value is null ? "null" : JToken.FromObject(value).ToString(Formatting.None);
        }

        private static void AssertDescriptions(IEnumerable<string> expected, IEnumerable<string> actual)
        {
            Assert.Equal(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, actual));
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Expression_ShouldBeObservedWithEachOfItsParts_InTheOrderTheyFinish(TestType testType)
        {
            var transformer = "{ \"sum\": \"#valueOf($.a) + #valueOf($.b) * 2\" }";

            var actual = Observe(testType, "{ \"a\": 2, \"b\": 3 }", transformer).Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.sum Path '$.a' = 2",
                "Root $.sum MethodCall '#valueOf($.a)' = 2",
                "Root $.sum Path '$.b' = 3",
                "Root $.sum MethodCall '#valueOf($.b)' = 3",
                "Root $.sum Operator '#valueOf($.b) * 2' = 6",
                "Root $.sum Operator '#valueOf($.a) + #valueOf($.b) * 2' = 8",
                "Root $.sum Expression = 8"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void InterpolatedString_ShouldBeObservedWithEachOfItsExpressions(TestType testType)
        {
            var transformer = "{ \"text\": \"#trim('{$.a} and {$.b + 1}')\" }";

            var actual = Observe(testType, "{ \"a\": 2, \"b\": 3 }", transformer).Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.text Path '$.a' = 2",
                "Root $.text Path '$.b' = 3",
                "Root $.text Operator '$.b + 1' = 4",
                "Root $.text InterpolatedString ''{$.a} and {$.b + 1}'' = \"2 and 4\"",
                "Root $.text MethodCall '#trim('{$.a} and {$.b + 1}')' = \"2 and 4\"",
                "Root $.text Expression = \"2 and 4\""
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void NestedObjectsAndArrays_ShouldBeObservedAtTheirPaths(TestType testType)
        {
            var transformer = "{ \"outer\": { \"inner\": \"#valueOf($.a)\" }, \"list\": [ \"literal\", \"#valueOf($.b)\" ] }";

            var actual = Observe(testType, "{ \"a\": 1, \"b\": \"two\" }", transformer)
                .Where(x => x.Kind == EvaluationObservationKind.Expression)
                .Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.outer.inner Expression = 1",
                "Root $.list[1] Expression = \"two\""
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void LoopTemplate_ShouldBeObservedWhereItIsWritten_ForEachItem(TestType testType)
        {
            var transformer = "{ \"#foreach(@i in $.items) into 'out'\": [ { \"v\": \"@i.p * 10\" } ] }";

            var actual = Observe(testType, "{ \"items\": [ { \"p\": 1 }, { \"p\": 2 } ] }", transformer).Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.#foreach(@i in $.items) into 'out' (name) Path '$.items' = [{\"p\":1},{\"p\":2}]",
                "Root $.#foreach(@i in $.items) into 'out'[0].v Variable '@i' = {\"p\":1}",
                "Root $.#foreach(@i in $.items) into 'out'[0].v PropertyDereference '@i.p' = 1",
                "Root $.#foreach(@i in $.items) into 'out'[0].v Operator '@i.p * 10' = 10",
                "Root $.#foreach(@i in $.items) into 'out'[0].v Expression = 10",
                "Root $.#foreach(@i in $.items) into 'out'[0].v Variable '@i' = {\"p\":2}",
                "Root $.#foreach(@i in $.items) into 'out'[0].v PropertyDereference '@i.p' = 2",
                "Root $.#foreach(@i in $.items) into 'out'[0].v Operator '@i.p * 10' = 20",
                "Root $.#foreach(@i in $.items) into 'out'[0].v Expression = 20",
                "Root $.#foreach(@i in $.items) into 'out' (name) MethodCall '#foreach(@i in $.items) into 'out'' = [{\"v\":10},{\"v\":20}]",
                "Root $.#foreach(@i in $.items) into 'out' (name) Expression = [{\"v\":10},{\"v\":20}]"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void ObjectLoopTemplate_ShouldBeObservedWhereItIsWritten(TestType testType)
        {
            var transformer = "{ \"#foreach(@i in $.items) into 'out'\": { \"v\": \"@i + 1\" } }";

            var actual = Observe(testType, "{ \"items\": [ 1, 2 ] }", transformer)
                .Where(x => x.Kind == EvaluationObservationKind.Operator)
                .Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.#foreach(@i in $.items) into 'out'.v Operator '@i + 1' = 2",
                "Root $.#foreach(@i in $.items) into 'out'.v Operator '@i + 1' = 3"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void NestedLoopTemplates_ShouldBeObservedWhereTheyAreWritten(TestType testType)
        {
            var transformer = "{ \"#foreach(@g in $.groups) into 'groups'\": [ { \"#foreach(@x in @g.xs) into 'items'\": [ \"@x * 2\" ] } ] }";

            var actual = Observe(testType, "{ \"groups\": [ { \"xs\": [ 1, 2 ] }, { \"xs\": [ 3 ] } ] }", transformer)
                .Where(x => x.Kind == EvaluationObservationKind.Operator)
                .Select(x => Describe(x, transformer));

            var path = "$.#foreach(@g in $.groups) into 'groups'[0].#foreach(@x in @g.xs) into 'items'[0]";

            AssertDescriptions(new[]
            {
                $"Root {path} Operator '@x * 2' = 2",
                $"Root {path} Operator '@x * 2' = 4",
                $"Root {path} Operator '@x * 2' = 6"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void VariableDeclaration_ShouldOnlyBeObservedForItsValue(TestType testType)
        {
            var transformer = "{ \"@x\": \"#valueOf($.a)\", \"odd\": \"@x % 2 == 1\" }";

            var actual = Observe(testType, "{ \"a\": 5 }", transformer).Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.@x Path '$.a' = 5",
                "Root $.@x MethodCall '#valueOf($.a)' = 5",
                "Root $.@x Expression = 5",
                "Root $.odd Variable '@x' = 5",
                "Root $.odd Operator '@x % 2' = 1",
                "Root $.odd Operator '@x % 2 == 1' = true",
                "Root $.odd Expression = true"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void LambdaBody_ShouldBeObservedEachTimeItRuns(TestType testType)
        {
            var transformer = "{ \"evens\": \"#where($.list, @n: @n % 2 == 0)\" }";

            var actual = Observe(testType, "{ \"list\": [ 1, 2, 3 ] }", transformer)
                .Where(x => x.Kind != EvaluationObservationKind.Variable)
                .Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.evens Path '$.list' = [1,2,3]",
                "Root $.evens Operator '@n % 2' = 1",
                "Root $.evens Operator '@n % 2 == 0' = false",
                "Root $.evens Operator '@n % 2' = 0",
                "Root $.evens Operator '@n % 2 == 0' = true",
                "Root $.evens Operator '@n % 2' = 1",
                "Root $.evens Operator '@n % 2 == 0' = false",
                "Root $.evens MethodCall '#where($.list, @n: @n % 2 == 0)' = [2]",
                "Root $.evens Expression = [2]"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void PipedMethodCalls_ShouldEachBeObservedWithTheChainUpToThem(TestType testType)
        {
            var transformer = "{ \"@o\": \"#valueOf($.o)\", \"chain\": \"#valueOf($.s)->#trim()->#toUpperCase()\", \"grouped\": \"(#valueOf($.s) ?? 'x')->#length()\", \"dereferenced\": \"@o.n->#trim()\" }";

            var actual = Observe(testType, "{ \"s\": \" hi \", \"o\": { \"n\": \" x \" } }", transformer)
                .Where(x => !x.PathSegments.Contains("@o") && x.Kind != EvaluationObservationKind.Expression && x.Kind != EvaluationObservationKind.Path)
                .Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.chain MethodCall '#valueOf($.s)' = \" hi \"",
                "Root $.chain MethodCall '#valueOf($.s)->#trim()' = \"hi\"",
                "Root $.chain MethodCall '#valueOf($.s)->#trim()->#toUpperCase()' = \"HI\"",
                "Root $.grouped MethodCall '#valueOf($.s)' = \" hi \"",
                "Root $.grouped Operator '#valueOf($.s) ?? 'x'' = \" hi \"",
                "Root $.grouped MethodCall '(#valueOf($.s) ?? 'x')->#length()' = 4",
                "Root $.dereferenced Variable '@o' = {\"n\":\" x \"}",
                "Root $.dereferenced PropertyDereference '@o.n' = \" x \"",
                "Root $.dereferenced MethodCall '@o.n->#trim()' = \"x\""
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void MatchCases_ShouldBeObservedWhereTheyAreWritten(TestType testType)
        {
            var transformer = "{ \"#match($.a as @v) into 'size'\": [ { \"#given(@v > 3)\": \"#toUpperCase('big')\" }, { \"#default()\": \"'small'\" } ] }";

            var actual = Observe(testType, "{ \"a\": 5 }", transformer)
                .Where(x => x.Kind != EvaluationObservationKind.Variable)
                .Select(x => Describe(x, transformer));

            var match = "$.#match($.a as @v) into 'size'";

            AssertDescriptions(new[]
            {
                $"Root {match}[0].#given(@v > 3) (name) Operator '@v > 3' = true",
                $"Root {match}[0].#given(@v > 3) (name) MethodCall '#given(@v > 3)' = true",
                $"Root {match}[0].#given(@v > 3) (name) Expression = true",
                $"Root {match}[0].#given(@v > 3) MethodCall '#toUpperCase('big')' = \"BIG\"",
                $"Root {match}[0].#given(@v > 3) Expression = \"BIG\"",
                $"Root {match} (name) MethodCall '#match($.a as @v) into 'size'' = \"BIG\"",
                $"Root {match} (name) Expression = \"BIG\""
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Statements_ShouldBeObservedWhereTheyAreWritten(TestType testType)
        {
            var transformer = "{ \"#using($.o as @o) into 'result'\": [ \"#removeAt(@o.b)\" ] }";

            var actual = Observe(testType, "{ \"o\": { \"a\": 1, \"b\": 2 } }", transformer)
                .Where(x => x.Kind == EvaluationObservationKind.Expression)
                .Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.#using($.o as @o) into 'result'[0] Expression = 2",
                "Root $.#using($.o as @o) into 'result' (name) Expression = {\"a\":1}"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void CalledTransformer_ShouldBeObservedUnderItsName(TestType testType)
        {
            var called = "{ \"doubled\": \"#valueOf($.n) * 2\" }";
            var transformer = "{ \"result\": \"#transformWith($.inner, 'doubler')\" }";

            var actual = Observe(testType, "{ \"inner\": { \"n\": 4 } }", transformer, new TransformerRegistration("doubler", called))
                .Where(x => x.Kind == EvaluationObservationKind.Expression || x.Kind == EvaluationObservationKind.Operator)
                .Select(x => Describe(x, transformer, called));

            AssertDescriptions(new[]
            {
                "doubler $.doubled Operator '#valueOf($.n) * 2' = 8",
                "doubler $.doubled Expression = 8",
                "Root $.result Expression = {\"doubled\":8}"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void EvaluatedText_ShouldOnlyBeObservedAsTheCallThatEvaluatesIt(TestType testType)
        {
            var transformer = "{ \"result\": \"#eval('1 + 2')\" }";

            var actual = Observe(testType, "{}", transformer).Select(x => Describe(x, transformer));

            AssertDescriptions(new[]
            {
                "Root $.result MethodCall '#eval('1 + 2')' = 3",
                "Root $.result Expression = 3"
            }, actual);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void FailingExpression_ShouldBeObservedWithItsError(TestType testType)
        {
            var transformer = "{ \"result\": \"#valueOf($.a) / 0\" }";
            var recorder = new Recorder();
            var context = CreateContext(testType, JoltOptions.Default.WithEvaluationObserver(recorder)).UseTransformer(transformer);

            Assert.ThrowsAny<Exception>(() => new JoltTransformer<IJsonContext>(context).Transform("{ \"a\": 1 }"));

            AssertDescriptions(new[]
            {
                "Root $.result Path '$.a' = 1",
                "Root $.result MethodCall '#valueOf($.a)' = 1",
                "Root $.result Operator '#valueOf($.a) / 0' ! JLT587",
                "Root $.result Expression ! JLT587"
            }, recorder.Observations.Select(x => Describe(x, transformer)));
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void FailingExpression_InLooseMode_ShouldBeObservedAndTheRestStillObserved(TestType testType)
        {
            var transformer = "{ \"bad\": \"#valueOf($.a) / 0\", \"good\": \"#valueOf($.a) + 1\" }";
            var recorder = new Recorder();
            var context = CreateContext(testType, JoltOptions.Default.WithLooseErrorHandling().WithEvaluationObserver(recorder)).UseTransformer(transformer);

            new JoltTransformer<IJsonContext>(context).Transform("{ \"a\": 1 }");

            AssertDescriptions(new[]
            {
                "Root $.bad Expression ! JLT587",
                "Root $.good Expression = 2"
            }, recorder.Observations.Where(x => x.Kind == EvaluationObservationKind.Expression).Select(x => Describe(x, transformer)));
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Times_ShouldIncludeTheirPartsInTotal_AndLeaveThemOutOfSelf(TestType testType)
        {
            var transformer = "{ \"result\": \"#valueOf($.a) + #valueOf($.b)\" }";

            var observations = Observe(testType, "{ \"a\": 1, \"b\": 2 }", transformer);
            var whole = observations.Single(x => x.Kind == EvaluationObservationKind.Operator);
            var parts = observations.Where(x => x.Kind == EvaluationObservationKind.MethodCall).ToArray();

            (whole.Elapsed >= parts.Aggregate(TimeSpan.Zero, (total, x) => total + x.Elapsed)).Should().BeTrue("because an expression's time includes its parts");
            (whole.SelfElapsed <= whole.Elapsed - parts.Aggregate(TimeSpan.Zero, (total, x) => total + x.Elapsed) + TimeSpan.FromTicks(1)).Should().BeTrue("because an expression's own time leaves its parts out");
            observations.All(x => x.SelfElapsed >= TimeSpan.Zero && x.SelfElapsed <= x.Elapsed).Should().BeTrue("because no time is negative or more than the total");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void WithoutObserver_ShouldTransformAsBefore(TestType testType)
        {
            var context = CreateContext(testType, JoltOptions.Default).UseTransformer("{ \"sum\": \"#valueOf($.a) % 3\" }");

            var output = new JoltTransformer<IJsonContext>(context).Transform("{ \"a\": 7 }");

            JToken.Parse(output).ToString(Formatting.None).Should().Be("{\"sum\":1}", "because the observer only watches");
        }
    }
}
