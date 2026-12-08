using Jolt.Testing.Assertions;
using Jolt.Exceptions;
using Jolt.Library;
using Jolt.Parsing;
using Jolt.Structure;
using Jolt.Testing.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace Jolt.Testing.Unit
{
    public abstract class JoltTransformerValidatorTests
    {
        protected sealed class ValidationTest
        {
            public string Name { get; set; }
            public IJsonObject Transformer { get; set; }
            public string[] RegisteredTransformers { get; set; }
            public string[] ExpectedIssues { get; set; }
        }

        public static IEnumerable<object[]> GetTestData()
        {
            var validationsFile = "Validations";

            yield return new object[] { TestType.DotNet, validationsFile };
            yield return new object[] { TestType.Newtonsoft, validationsFile };
        }
        
        protected abstract IJsonContext CreateContext(TestType testType);

        private void ExecuteValidationTests(TestType testType, string validationsFile)
        {
            var context = CreateContext(testType);

            var validationsJson = TestResource.ReadValidations(validationsFile);
            var validations = context.JsonTokenReader.Read(validationsJson).AsObject();
            
            var tests = validations["validations"].AsArray().Select(x => x.AsObject()).Select(v => new ValidationTest
            {
                Name = v["name"].AsValue().ToString(),
                Transformer = v["transformer"].AsObject(),
                RegisteredTransformers = v["registeredTransformers"]?.AsArray().Select(x => x.AsValue().ToString()).ToArray() ?? Array.Empty<string>(),
                ExpectedIssues = v["expectedIssues"].AsArray().Select(x => x.AsValue().ToString()).ToArray()
            });

            foreach(var test in tests)
            {
                // Each test gets its own context, since registered transformers would otherwise carry over between tests.
                var testContext = CreateContext(testType).RegisterAllTransformers(test.RegisteredTransformers.Select(x => new TransformerRegistration(x, "{}")));
                var validator = new JoltTransformerValidator<IJsonContext>(testContext);
                var issues = validator.Validate(test.Transformer).ToArray();

                if (test.ExpectedIssues.Length == 0)
                {
                    issues.Length.Should().Be(0, "because no issues were expected");
                }
                else
                {
                    issues.Length.Should().Be(test.ExpectedIssues.Length, "because that's the number of issues expected");

                    for (int i = 0; i < test.ExpectedIssues.Length; i++)
                    {
                        ((ExceptionCode)Enum.Parse(typeof(ExceptionCode), test.ExpectedIssues[i])).Should().Be(issues[i].Code, "because that was the expected exception code for this issue");
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(GetTestData))]
        public void ValidateTransformer_WithValidTransformerType_ShouldHaveNoIssues(TestType testType, string validationsFile)
        {
            ExecuteValidationTests(testType, validationsFile);
        }

        [Theory]
        [MemberData(nameof(GetTestData))]
        public void ValidateTransformer_WithIssues_ShouldLocateEachIssue(TestType testType, string validationsFile)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read(@"{
                ""#foreach(@x in @missing) into 'items'"": [ { ""value"": ""@x"" } ],
                ""unknown"": ""#valueOf(@undeclared)"",
                ""broken"": ""#valueOf(""
            }").AsObject();

            var properties = transformer.ToArray();
            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            issues.Length.Should().Be(3, "because each property has one issue");

            issues[0].Code.Should().Be(ExceptionCode.AttemptedToUseUndeclaredVariable, "because @missing is not declared");
            issues[0].TransformerExpressionPath.Should().Be(properties[0].FullPath, "because the issue is in the first property");
            issues[0].IsInPropertyName.Should().Be(true, "because the issue is in the property name");

            issues[1].Code.Should().Be(ExceptionCode.AttemptedToUseUndeclaredVariable, "because @undeclared is not declared");
            issues[1].TransformerExpressionPath.Should().Be(transformer["unknown"].FullPath, "because the issue is in the second property");
            issues[1].IsInPropertyName.Should().Be(false, "because the issue is in the property value");

            issues[2].Type.Should().Be(ValidationIssueType.SyntaxError, "because the expression is incomplete");
            issues[2].TransformerExpressionPath.Should().Be(transformer["broken"].FullPath, "because the issue is in the third property");
            issues[2].IsInPropertyName.Should().Be(false, "because the issue is in the property value");

            issues[0].Span.Should().Be(new ExpressionSpan(15, 8), "because that is where @missing is in the property name");
            issues[1].Span.Should().Be(new ExpressionSpan(9, 11), "because that is where @undeclared is in the property value");
            issues[2].Span.Should().Be(new ExpressionSpan(9, 0), "because the expression ends where the parameters were expected");
        }

        /// <summary>
        /// Gives each case once for each JSON library, with the test type first (e.g. a case of an expression and the text
        /// of its issue becomes a test type, an expression and the text of its issue).
        /// </summary>
        private static IEnumerable<object[]> ForEachTestType(params object[][] cases)
        {
            foreach (var testType in new[] { TestType.DotNet, TestType.Newtonsoft })
                foreach (var testCase in cases)
                    yield return new object[] { testType }.Concat(testCase).ToArray();
        }

        public static IEnumerable<object[]> GetExpressionsWithIssues() => ForEachTestType(
            new object[] { "#valueOf($.a) + @missing", "@missing" },
            new object[] { "#nope($.a)", "#nope" },
            new object[] { "#valueOf($.a)->#nope()", "#nope" },
            new object[] { "#currentDateTime('extra')", "#currentDateTime" },
            new object[] { "#valueOf($.a)->#eval()", "#eval" },
            new object[] { "#reduce($.a, @acc;@current: @acc + @current + @other)", "@other" },
            new object[] { "#transformWith($.a, 'person')", "'person'" },
            new object[] { "#valueOf(@x?.y)", "@x" },
            new object[] { "#valueOf(@xs[1..2])", "@xs" },
            new object[] { "#valueOf(  $.a  ,  @y  )", "#valueOf" },
            new object[] { "#valueOf(   @y   )", "@y" },
            new object[] { "#valueOf($.a) @b", "@b" },
            new object[] { "#valueOf($.a)) + 1", ") + 1" },
            new object[] { "(#valueOf($.a) == )", "==" },
            new object[] { "#valueOf($.a) &&", "&&" },
            new object[] { "#trim('Hi {@missing}!')", "@missing" },
            new object[] { "#trim('a{'b{@missing}'}')", "@missing" },
            new object[] { "#trim('Hi {#nope()}')", "#nope" },
            new object[] { "#trim('a{}b')", "}" },
            new object[] { "#trim('a{$.a $.b}')", "$.b" },
            new object[] { "#trim(/a+/)", "/a+/" },
            new object[] { "#length([1, /a+/i])", "/a+/i" },
            new object[] { "#isRegexMatch($.a, /a+/, /b/)", "#isRegexMatch" },
            new object[] { "#isRegexMatch($.a, /a(/)", "/a(/" },
            new object[] { "#isRegexMatch($.a, //)", "//" },
            new object[] { "#isRegexMatch($.a, /a/ig)", "g" },
            new object[] { "#isRegexMatch($.a, /a)", "/a)" });

        public static IEnumerable<object[]> GetArrayPatternsWithSegmentIssues() => ForEachTestType(
            new object[] { "[_, 2 in 3..5, 7]", "2 in 3..5" },
            new object[] { "[2 in 3..3]", "2 in 3..3" },
            new object[] { "[2 in ..^2, _, _, _]", "2 in ..^2" },
            new object[] { "[_ in ..2, _ in 1..]", "_ in 1.." },
            new object[] { "[_ in ^2.., _, _]", "_ in ^2.." },
            new object[] { "{ 'a': [_, _ in 0..] }", "_ in 0.." },
            new object[] { "[[_, _ in 0..]]", "_ in 0.." },
            new object[] { "[{ 'a': [_, _ in 0..] } in ..]", "_ in 0.." });

        public static IEnumerable<object[]> GetArrayPatternsWithoutSegmentIssues() => ForEachTestType(
            new object[] { "[_ in ..]" },
            new object[] { "[_, _ in ..]" },
            new object[] { "[1, 2 in ..^3, _, 5, 6]" },
            new object[] { "[1, _ in .., 2 in 3..5, _ in ..]" },
            new object[] { "[_ in .., 3, _ in ..]" },
            new object[] { "[1, @rest in ..]" },
            new object[] { "[_, _ in 1..^1, _]" },
            new object[] { "{ 'a': ['x', _ in ..] }" },
            new object[] { "[{ 'a': _ }]" },
            new object[] { "[[1, _ in ..], { 'b': [_ in ..] } in ..]" });

        public static IEnumerable<object[]> GetPatternsWithCapturesRepeatedBySegments() => ForEachTestType(
            new object[] { "[{ 'name': @name } in ..]", "@name" },
            new object[] { "[_, { 'name': @name } in 1..]", "@name" },
            new object[] { "[{ 'name': @name } in ..^1, _]", "@name" },
            new object[] { "[{ 'name': @name } in 0..2]", "@name" },
            new object[] { "[{ 'name': @name } in 0..^1, _]", "@name" },
            new object[] { "[_, { 'name': @name } in ..3, _ in ..]", "@name" },
            new object[] { "[{ 'name': _, 'tags': [@firstTag, _ in ..] } in ..]", "@firstTag" },
            new object[] { "[{ 'tags': [@tags in ..] } in ..]", "@tags" },
            new object[] { "[{ 'inner': { 'value': @value } } in ..]", "@value" },
            new object[] { "[[@first, _ in ..] in ..]", "@first" },
            new object[] { "{ 'people': [{ 'name': @name } in ..] }", "@name" },
            new object[] { "[{ 'a': [{ 'b': @b } in 0..1] } in ..]", "@b" });

        public static IEnumerable<object[]> GetPatternsWithCapturesOfOneElementWithinSegments() => ForEachTestType(
            new object[] { "[{ 'name': @name } in 0..1]", "@name" },
            new object[] { "[{ 'name': @name } in ^1..^0]", "@name" },
            new object[] { "[_, { 'name': @name } in ..2, _ in ..]", "@name" },
            new object[] { "[_ in .., { 'name': @name } in ^2.., _]", "@name" },
            new object[] { "[_, _, { 'name': @name } in 2..3, _ in ..]", "@name" },
            new object[] { "[{ 'name': @name }, _ in ..]", "@name" },
            new object[] { "[@people in ..]", "@people" },
            new object[] { "[{ 'tags': [@tags in ..] } in 0..1]", "@tags" },
            new object[] { "[{ 'name': 'Ann' } in ..]", "'matched'" },
            new object[] { "[{ 'name': @x } in ..]", "@x" });

        [Theory]
        [MemberData(nameof(GetPatternsWithCapturesRepeatedBySegments))]
        public void ValidateTransformer_WithCaptureWithinSegmentOfMoreThanOneElement_ShouldReportIt(TestType testType, string pattern, string variableName)
        {
            var issue = ValidateMatchCase(testType, pattern, variableName).Single();
            var span = issue.Span ?? throw new InvalidOperationException("The issue should have a span.");
            var caseExpression = $"#is({pattern})";

            issue.Code.Should().Be(ExceptionCode.VariableCapturedForEachElementOfArrayPatternSegment, "because the variable would be captured once for each element the segment matches");
            caseExpression.Substring(span.Start, span.Length).Should().Be(variableName, "because that is the variable that would be captured more than once");
            issue.Message.Contains("only the last element's value would be kept").Should().Be(true, "because the message should say which capture is kept");
        }

        [Theory]
        [MemberData(nameof(GetPatternsWithCapturesOfOneElementWithinSegments))]
        public void ValidateTransformer_WithCaptureWithinSegmentOfOneElement_ShouldHaveNoIssues(TestType testType, string pattern, string caseValue)
        {
            ValidateMatchCase(testType, pattern, caseValue).Length.Should().Be(0, "because the variable is captured once, or is already declared");
        }

        private ValidationIssue[] ValidateMatchCase(TestType testType, string pattern, string caseValue = "'matched'")
        {
            var context = CreateContext(testType);
            var caseKey = System.Text.Json.JsonSerializer.Serialize($"#is({pattern})");
            var caseText = System.Text.Json.JsonSerializer.Serialize(caseValue);
            var transformer = context.JsonTokenReader.Read($"{{ \"#match($.a as @x) into 'result'\": [ {{ {caseKey}: {caseText} }} ] }}").AsObject();

            return new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();
        }

        [Theory]
        [MemberData(nameof(GetArrayPatternsWithSegmentIssues))]
        public void ValidateTransformer_WithSegmentThatCanNeverMatch_ShouldReportItWhereItIs(TestType testType, string pattern, string expectedText)
        {
            var issue = ValidateMatchCase(testType, pattern).Single();
            var span = issue.Span ?? throw new InvalidOperationException("The issue should have a span.");
            var caseExpression = $"#is({pattern})";

            issue.Code.Should().Be(ExceptionCode.ArrayPatternSegmentBoundsCanNeverMatch, "because the segment's bounds conflict with the rest of the pattern");
            caseExpression.Substring(span.Start, span.Length).Should().Be(expectedText, "because that is the segment whose bounds conflict");
        }

        [Theory]
        [MemberData(nameof(GetArrayPatternsWithoutSegmentIssues))]
        public void ValidateTransformer_WithSegmentThatCanMatch_ShouldHaveNoIssues(TestType testType, string pattern)
        {
            ValidateMatchCase(testType, pattern, "@x").Length.Should().Be(0, "because the segment's bounds can line up with the rest of the pattern");
        }

        [Theory]
        [MemberData(nameof(GetTestData))]
        public void ValidateTransformer_WithSegmentOutsideOfArrayPattern_ShouldReportIt(TestType testType, string validationsFile)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read("{ \"values\": \"[1 in ..]\", \"#match($.a as @x) into 'r'\": [ { \"#is([[_ in ..]])\": 1 } ] }").AsObject();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            string.Join(", ", issues.Select(x => x.Code)).Should().Be($"{ExceptionCode.UnableToUseArrayPatternSegmentOutsideOfArrayPattern}",
                "because a segment is only part of an array pattern in #is, which includes an array within one's elements");
        }

        public static IEnumerable<object[]> GetArrayLiteralsWithUnexpectedTokens() => ForEachTestType(
            new object[] { "[ 1, ) ]" },
            new object[] { "[ ) ]" },
            new object[] { "[ 1 2 ]" });

        [Theory]
        [MemberData(nameof(GetExpressionsWithIssues))]
        public void ValidateTransformer_WithIssue_ShouldLocateItWithinTheExpression(TestType testType, string expression, string expectedText)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read($"{{ \"result\": {System.Text.Json.JsonSerializer.Serialize(expression)} }}").AsObject();

            var issue = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).First();
            var span = issue.Span ?? throw new InvalidOperationException("The issue should have a span.");

            expression.Substring(span.Start, span.Length).Should().Be(expectedText, "because that is the part of the expression with the issue");
        }

        public static IEnumerable<object[]> GetRegexLiteralUses() => ForEachTestType(
            new object[] { @"#isRegexMatch($.a, /^\d{3}$/i)", null },
            new object[] { "#valueOf($.a)->#isRegexMatch(/[/a-z]+/)", null },
            new object[] { @"#regexReplace($.a, /\D/, '')", null },
            new object[] { "#valueOf($.a) / 2", null },
            new object[] { "#trim(/a+/)", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#regexReplace($.a, /a/, /b/)", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#isRegexMatch($.a, (/a/))", null },
            new object[] { "#isRegexMatch($.a, /a)", ExceptionCode.ExpectedForwardSlashToEndRegexLiteralButFoundEndOfExpression },
            new object[] { "#isRegexMatch($.a, /a/g)", ExceptionCode.UnableToUseFlagInRegexLiteral },
            new object[] { "#isRegexMatch($.a, /a/ii)", ExceptionCode.UnableToUseFlagInRegexLiteral },
            new object[] { "#isRegexMatch($.a, /[a/)", ExceptionCode.ExpectedForwardSlashToEndRegexLiteralButFoundEndOfExpression },
            new object[] { "#isRegexMatch($.a, /a{2,1}/)", ExceptionCode.UnableToParseRegexLiteralPattern },
            new object[] { "[/a/]", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "{ 'a': /a/ }", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#valueOf($.a)[/a/]", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#valueOf($.a)[1] / 2", null },
            new object[] { "#select($.a, @x: /a/)", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter });

        [Theory]
        [MemberData(nameof(GetRegexLiteralUses))]
        public void ValidateTransformer_WithRegexLiteral_ShouldOnlyAllowItAsAPatternArgument(TestType testType, string expression, ExceptionCode? expectedCode)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read($"{{ \"result\": {System.Text.Json.JsonSerializer.Serialize(expression)} }}").AsObject();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            if (expectedCode is null)
            {
                issues.Length.Should().Be(0, "because a regex literal can be given to a parameter that takes a pattern");
            }
            else
            {
                issues.Length.Should().Be(1, "because there's one problem with the regex literal");
                issues[0].Code.Should().Be(expectedCode.Value, "because that's the problem with the regex literal");
            }
        }

        public static IEnumerable<object[]> GetRegexLiteralMatchCases() => ForEachTestType(
            new object[] { @"#is(/^\d{3}$/i)", null },
            new object[] { "#is(/^a/) && #is(string)", null },
            new object[] { "#is(['a', /a/])", null },
            new object[] { "#is([/a/])", null },
            new object[] { "#is([ /a/ in .., _])", null },
            new object[] { "#is({ 'a': /a/ })", null },
            new object[] { "#is({ 'a': [_, { 'b':/b/i } in ..] })", null },
            new object[] { "#is([@x[/a/]])", ExceptionCode.UnableToMatchAgainstVariablePropertyOrIndexInPattern },
            new object[] { "#is([#length(@x[/a/])])", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#is([#trim(/a/)])", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#given([/a/] == @x)", ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter },
            new object[] { "#is([/a/g])", ExceptionCode.UnableToUseFlagInRegexLiteral },
            new object[] { "#is(/a/g)", ExceptionCode.UnableToUseFlagInRegexLiteral });

        [Theory]
        [MemberData(nameof(GetRegexLiteralMatchCases))]
        public void ValidateTransformer_WithRegexLiteralInMatchCase_ShouldOnlyAllowItInThePatternOfIs(TestType testType, string matchCase, ExceptionCode? expectedCode)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read($"{{ \"#match($.a as @x) into 'result'\": [ {{ {System.Text.Json.JsonSerializer.Serialize(matchCase)}: \"'matched'\" }}, {{ \"#default()\": \"'other'\" }} ] }}").AsObject();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            if (expectedCode is null)
            {
                issues.Length.Should().Be(0, "because a regex literal can be the argument of #is, or an element or property value of its pattern");
            }
            else
            {
                issues.Length.Should().Be(1, "because there's one problem with the regex literal");
                issues[0].Code.Should().Be(expectedCode.Value, "because that's the problem with the regex literal");
            }
        }

        public static IEnumerable<object[]> GetDirectCaptureMatchCases() => ForEachTestType(
            new object[] { "#is(@value)", "@value" },
            new object[] { "#is(@value) && #given(@value.total > 100)", "@value.id" },
            new object[] { "#is(@value) && #is({ 'id': @id })", "'{@value.total} {@id}'" });

        [Theory]
        [MemberData(nameof(GetDirectCaptureMatchCases))]
        public void ValidateTransformer_WithVariableAsWholePatternOfIs_ShouldDeclareItForTheRestOfTheCase(TestType testType, string matchCase, string caseValue)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read($"{{ \"#match($.a as @x) into 'result'\": [ {{ {System.Text.Json.JsonSerializer.Serialize(matchCase)}: {System.Text.Json.JsonSerializer.Serialize(caseValue)} }} ] }}").AsObject();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            issues.Length.Should().Be(0, "because a variable that's the whole pattern of #is captures the value, so it's declared after it");
        }

        public static IEnumerable<object[]> GetVariablePropertiesAndIndexesInPatterns() => ForEachTestType(
            new object[] { "#is(@x.total)", true },
            new object[] { "#is(@x?.total)", true },
            new object[] { "#is(@x[0])", true },
            new object[] { "#is(@x[1..3])", true },
            new object[] { "#is([_, @x[0]])", true },
            new object[] { "#is({ 'a': @x.a })", true },
            new object[] { "#is({ 'a': [@x.a in ..] })", true },
            new object[] { "#is(@value) && #given(@value.total > @x.total)", false },
            new object[] { "#is([#length(@x[0])])", false });

        [Theory]
        [MemberData(nameof(GetVariablePropertiesAndIndexesInPatterns))]
        public void ValidateTransformer_WithVariablePropertyOrIndexInPatternOfIs_ShouldReportIssue(TestType testType, string matchCase, bool isReported)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read($"{{ \"#match($.a as @x) into 'result'\": [ {{ {System.Text.Json.JsonSerializer.Serialize(matchCase)}: \"'matched'\" }} ] }}").AsObject();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            if (isReported)
            {
                issues.Length.Should().Be(1, "because a pattern can only have a variable on its own");
                issues[0].Code.Should().Be(ExceptionCode.UnableToMatchAgainstVariablePropertyOrIndexInPattern, "because a property or index of a variable can't be part of a pattern");
                issues[0].Span.Should().NotBeNull("because the issue should point at the property or index");
            }
            else
            {
                issues.Length.Should().Be(0, "because the property or index isn't part of the pattern");
            }
        }

        [Fact]
        public void ValidateTransformer_WithVariableCapturedInAnotherCase_ShouldReportItAsUndeclared()
        {
            var context = CreateContext(TestType.DotNet);
            var transformer = context.JsonTokenReader.Read("{ \"#match($.a as @x) into 'result'\": [ { \"#is(@value) && #given(#isNull(@value))\": \"'null'\" }, { \"#default()\": \"@value\" } ] }").AsObject();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            issues.Length.Should().Be(1, "because a captured variable is only declared within its own case");
            issues[0].Code.Should().Be(ExceptionCode.AttemptedToUseUndeclaredVariable, "because the variable was captured by another case");
        }

        public static IEnumerable<object[]> GetTestTypes() => ForEachTestType(Array.Empty<object>());

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void ValidateTransformer_WithMoreThanOnePropertyInMatchCase_ShouldReportEachExtraPropertyByName(TestType testType)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read("{ \"#match($.a as @x) into 'result'\": [ { \"#is(string)\": \"'text'\", \"#given(@x == 1)\": \"'one'\", \"#default()\": \"'other'\" } ] }").AsObject();
            var caseProperties = transformer.First().Value.AsArray().First().AsObject().ToArray();

            var issues = new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray();

            issues.Length.Should().Be(2, "because each property after the first one is reported");

            for (var i = 0; i < issues.Length; i++)
            {
                var extraProperty = caseProperties[i + 1];

                issues[i].Type.Should().Be(ValidationIssueType.InvalidMatchCase, "because a case can only have a single property");
                issues[i].Code.Should().Be(ExceptionCode.MatchCaseBlockMustBeAnObjectWithExactlyOneProperty, "because a case can only have a single property");
                issues[i].TransformerExpressionPath.Should().Be(extraProperty.FullPath, "because the issue is about the extra property");
                issues[i].ExpressionText.Should().Be(extraProperty.PropertyName, "because the issue is about the extra property's name");
                issues[i].IsInPropertyName.Should().Be(true, "because the extra property's name is what should be marked");
                issues[i].Message.Contains($"'{extraProperty.PropertyName}'").Should().BeTrue("because the message names the extra property");
            }
        }

        [Theory]
        [MemberData(nameof(GetArrayLiteralsWithUnexpectedTokens))]
        public void ValidateTransformer_WithUnexpectedTokenAfterArrayLiteralElement_ShouldReportIssue(TestType testType, string expression)
        {
            var context = CreateContext(testType);
            var transformer = context.JsonTokenReader.Read($"{{ \"result\": {System.Text.Json.JsonSerializer.Serialize(expression)} }}").AsObject();

            // These were once read again and again without end, so the validation is given a time limit.
            var validation = System.Threading.Tasks.Task.Run(() => new JoltTransformerValidator<IJsonContext>(context).Validate(transformer).ToArray());

            validation.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue("because validating an array literal should finish");
            validation.Result.Any(x => x.Code == ExceptionCode.UnableToParseArrayLiteralElementAtPosition).Should().BeTrue("because the token after the element can't be read");
        }
    }
}
