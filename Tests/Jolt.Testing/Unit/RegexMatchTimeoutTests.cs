using Jolt.Exceptions;
using Jolt.Structure;
using Jolt.Testing.Assertions;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Xunit;

namespace Jolt.Testing.Unit
{
    /// <summary>
    /// Verifies that the regex methods stop matching a pattern that takes longer than the regex match timeout in the
    /// transformer's options, whether the pattern is a regex literal or a string, and that the timeout can be set.
    /// </summary>
    public abstract class RegexMatchTimeoutTests
    {
        // A nested quantifier that has to try every way of splitting the a's before it can fail at the '!', which takes
        // far longer than the short timeout below.

        private const string BacktrackingText = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!";

        private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(50);

        public static IEnumerable<object[]> GetTestTypes()
        {
            yield return new object[] { TestType.DotNet };
            yield return new object[] { TestType.Newtonsoft };
        }

        public static IEnumerable<object[]> GetBacktrackingExpressions()
        {
            foreach (var testType in new[] { TestType.DotNet, TestType.Newtonsoft })
            {
                yield return new object[] { testType, @"#isRegexMatch($.text, /^(a|aa)+$/)" };
                yield return new object[] { testType, @"#isRegexMatch($.text, '^(a|aa)+$')" };
                yield return new object[] { testType, @"#regexReplace($.text, /^(a|aa)+$/, 'b')" };
                yield return new object[] { testType, @"#regexReplace($.text, '^(a|aa)+$', 'b')" };
            }
        }

        protected abstract IJsonContext CreateContext(TestType testType, JoltOptions options);

        private string Transform(TestType testType, JoltOptions options, string expression, string text)
        {
            var context = CreateContext(testType, options).UseTransformer($"{{ \"result\": \"{expression}\" }}");
            var output = new JoltTransformer<IJsonContext>(context).Transform($"{{ \"text\": \"{text}\" }}");

            return context.JsonTokenReader.Read(output).AsObject()["result"].ToTypeOf<object>().ToString();
        }

        [Theory]
        [MemberData(nameof(GetBacktrackingExpressions))]
        public void Transform_WithPatternTakingLongerThanTimeout_ShouldStopWithError(TestType testType, string expression)
        {
            var options = JoltOptions.Default.WithRegexMatchTimeout(ShortTimeout);

            var error = Assert.ThrowsAny<JoltException>(() => Transform(testType, options, expression, BacktrackingText));

            // Like any error raised within a method, it's wrapped in one that names the method.

            error.Code.Should().Be(ExceptionCode.ExternalMethodInvocationCausedAnException, "because the error was raised within a method");

            var timeoutError = Assert.IsAssignableFrom<JoltException>(error.InnerException);

            timeoutError.Code.Should().Be(ExceptionCode.UnableToFinishRegexMatchWithinTimeout, "because matching should stop once it takes longer than the timeout");
            timeoutError.Message.Should().Be("Unable to finish matching the pattern '^(a|aa)+$' within the regex match timeout of 50 ms, which may mean that it backtracks heavily on this text. Simplify the pattern, or set a longer timeout with JoltOptions.WithRegexMatchTimeout", "because the message should name the pattern and the timeout");
            Assert.IsType<RegexMatchTimeoutException>(timeoutError.InnerException);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithRegexLiteralAndAnotherTimeout_ShouldKeepItsFlags(TestType testType)
        {
            var options = JoltOptions.Default.WithRegexMatchTimeout(TimeSpan.FromSeconds(5));

            Transform(testType, options, "#isRegexMatch($.text, /^abc$/i)", "ABC")
                .Should().Be("True", "because the regex literal built again for another timeout should still ignore case");
            Transform(testType, options, "#regexReplace($.text, /(?<first>a)(b)/n, '[$1]')", "abc")
                .Should().Be("[a]c", "because the regex literal built again for another timeout should still only capture named groups");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithInfiniteTimeout_ShouldMatch(TestType testType)
        {
            var options = JoltOptions.Default.WithRegexMatchTimeout(Regex.InfiniteMatchTimeout);

            Transform(testType, options, "#isRegexMatch($.text, /^a+$/)", "aaa")
                .Should().Be("True", "because a pattern should still match without a time limit");
        }

        [Fact]
        public void Options_ByDefault_ShouldHaveOneSecondTimeout()
        {
            JoltOptions.Default.RegexMatchTimeout.Should().Be(TimeSpan.FromSeconds(1), "because matching should be limited unless the options say otherwise");
            JoltOptions.DefaultRegexMatchTimeout.Should().Be(TimeSpan.FromSeconds(1), "because the default timeout is one second");
        }

        [Fact]
        public void WithRegexMatchTimeout_WithTimeoutOutOfRange_ShouldThrow()
        {
            foreach (var timeout in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1), TimeSpan.FromDays(25) })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => JoltOptions.Default.WithRegexMatchTimeout(timeout));
            }
        }
    }
}
