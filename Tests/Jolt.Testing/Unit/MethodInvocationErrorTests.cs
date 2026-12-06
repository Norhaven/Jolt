using Jolt.Exceptions;
using Jolt.Library;
using Jolt.Structure;
using Jolt.Testing.Assertions;
using System;
using System.Collections.Generic;
using Xunit;

namespace Jolt.Testing.Unit
{
    /// <summary>
    /// Verifies that an error raised within a method call is always reported as a Jolt error, naming the method as
    /// it's called in the transformer, with the method's own error as its inner exception.
    /// </summary>
    public abstract class MethodInvocationErrorTests
    {
        public static IEnumerable<object[]> GetTestTypes()
        {
            yield return new object[] { TestType.DotNet };
            yield return new object[] { TestType.Newtonsoft };
        }

        protected abstract IJsonContext CreateContext(TestType testType);

        public static class FailingMethods
        {
            public static string FailWithDotNetError(string value) => throw new InvalidOperationException($"Unable to use '{value}'");
        }

        private JoltException TransformWithError(TestType testType, string transformer, params MethodRegistration[] methods)
        {
            var context = CreateContext(testType).UseTransformer(transformer).RegisterAllMethods(methods);
            var jolt = new JoltTransformer<IJsonContext>(context);

            return Assert.ThrowsAny<JoltException>(() => jolt.Transform("{ \"items\": [ 1, 2 ] }"));
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithExternalMethodRaisingNonJoltError_ShouldWrapItInJoltError(TestType testType)
        {
            var method = MethodRegistration.FromStaticMethod(typeof(FailingMethods), nameof(FailingMethods.FailWithDotNetError), "explode");

            var error = TransformWithError(testType, "{ \"result\": \"#explode('a')\" }", method);

            error.Code.Should().Be(ExceptionCode.ExternalMethodInvocationCausedAnException, "because the method raised an error of its own");
            error.Message.Should().Be("Call to method 'explode' caused an exception, check inner exception for details", "because the method is named by its alias");
            Assert.IsType<InvalidOperationException>(error.InnerException);
            error.InnerException.Message.Should().Be("Unable to use 'a'", "because the method's own error is kept");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithExternalMethodWithoutAlias_ShouldNameItsMethod(TestType testType)
        {
            var method = MethodRegistration.FromStaticMethod(typeof(FailingMethods), nameof(FailingMethods.FailWithDotNetError));

            var error = TransformWithError(testType, "{ \"result\": \"#FailWithDotNetError('a')\" }", method);

            error.Message.Should().Be("Call to method 'FailWithDotNetError' caused an exception, check inner exception for details", "because a method without an alias is named by its method name");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithDelegateMethodRaisingNonJoltError_ShouldWrapItInJoltError(TestType testType)
        {
            var method = MethodRegistration.FromDelegate("explode", new Func<string>(() => throw new FormatException("Not a number")));

            var error = TransformWithError(testType, "{ \"result\": \"#explode()\" }", method);

            error.Code.Should().Be(ExceptionCode.ExternalMethodInvocationCausedAnException, "because the delegate raised an error of its own");
            Assert.IsType<FormatException>(error.InnerException);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithPartOfAMonthOrYear_ShouldBeAnErrorRatherThanRounded(TestType testType)
        {
            foreach (var method in new[] { "addMonths", "addYears" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}('2024-01-15T10:30:00', 1.5)\" }}");

                error.Message.Should().Be($"Call to method '{method}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains("must be a whole number", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithTextThatIsNotADateForToEpoch_ShouldBeAnError(TestType testType)
        {
            var error = TransformWithError(testType, "{ \"result\": \"#toEpoch('not a date')\" }");

            error.Message.Should().Be("Call to method 'toEpoch' caused an exception, check inner exception for details", "because the library method raised an error of its own");
            Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
            Assert.Contains("Unable to convert 'not a date' to a Unix epoch time", error.InnerException.Message);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithTextThatIsNotADateForTicksBetween_ShouldBeAnErrorNamingTheArgument(TestType testType)
        {
            foreach (var (transformer, argument) in new[]
            {
                ("#ticksBetween('not a date', '2024-01-15T10:30:00Z')", "start"),
                ("#ticksBetween('2024-01-15T10:30:00Z', 'not a date')", "end")
            })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"{transformer}\" }}");

                error.Message.Should().Be("Call to method 'ticksBetween' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to get ticks between date times, the {argument} 'not a date' is not a valid date time", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithValueThatIsNotAStringForTicksBetween_ShouldBeAnErrorNamingItsType(TestType testType)
        {
            foreach (var (transformer, description) in new[]
            {
                ("#ticksBetween($.items, '2024-01-15T10:30:00Z')", "an array"),
                ("#ticksBetween(42, '2024-01-15T10:30:00Z')", "a number"),
                ("#ticksBetween(true, '2024-01-15T10:30:00Z')", "a boolean")
            })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"{transformer}\" }}");

                error.Message.Should().Be("Call to method 'ticksBetween' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to get ticks between date times, the start must be a date time string but was {description}", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithDateOutsideOfRangeOnceItsOffsetIsAppliedForTicksBetween_ShouldBeAnError(TestType testType)
        {
            var error = TransformWithError(testType, "{ \"result\": \"#ticksBetween('2024-01-15T10:30:00Z', '0001-01-01T00:00:00+01:00')\" }");

            error.Message.Should().Be("Call to method 'ticksBetween' caused an exception, check inner exception for details", "because the library method raised an error of its own");
            Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
            Assert.Contains("Unable to get ticks between date times, the end '0001-01-01T00:00:00+01:00'", error.InnerException.Message);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithNullForTicksBetween_ShouldBeAnError(TestType testType)
        {
            var error = TransformWithError(testType, "{ \"result\": \"#ticksBetween(null, '2024-01-15T10:30:00Z')\" }");

            error.Message.Should().Be("Call to method 'ticksBetween' caused an exception, check inner exception for details", "because a null value can't be used as a date time");
            var inner = Assert.IsAssignableFrom<JoltException>(error.InnerException);
            inner.Code.Should().Be(ExceptionCode.UnableToPerformLibraryCallOnNullValue, "because there's no date time to get the ticks from");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithPaddingThatIsEmpty_ShouldBeAnError(TestType testType)
        {
            foreach (var method in new[] { "padStart", "padEnd" })
            {
                var error = TransformWithError(testType, $"{{ \"@empty\": \"\", \"result\": \"#{method}('abc', 5, @empty)\" }}");

                error.Message.Should().Be($"Call to method '{method}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to pad with an empty string with method '{method}', the padding must have at least one character", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithPaddingLengthThatIsNotAWholeNumber_ShouldBeAnError(TestType testType)
        {
            foreach (var method in new[] { "padStart", "padEnd" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}('abc', 4.5, '0')\" }}");

                error.Message.Should().Be($"Call to method '{method}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to use 4.5 as the length for method '{method}', which must be a whole number", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithPaddingLengthBeyondTheLongestString_ShouldBeAnError(TestType testType)
        {
            var error = TransformWithError(testType, "{ \"result\": \"#padStart('abc', 3000000000, '0')\" }");

            error.Message.Should().Be("Call to method 'padStart' caused an exception, check inner exception for details", "because the library method raised an error of its own");
            Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
            Assert.Contains($"Unable to pad to a length of 3000000000 with method 'padStart', the length can be at most {int.MaxValue}", error.InnerException.Message);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithValueThatIsNotAStringOrNumberForStringMethods_ShouldBeAnErrorNamingItsType(TestType testType)
        {
            foreach (var method in new[] { "padStart($.items, 5)", "padEnd(true, 5)", "encodeAsBase64($.items)", "encodeAsUrlSafeBase64(true)", "encodeAsUrl(true)" })
            {
                var name = method.Substring(0, method.IndexOf('('));
                var description = method.Contains("$.items") ? "an array" : "a boolean";

                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}\" }}");

                error.Message.Should().Be($"Call to method '{name}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to use {description} with method '{name}', the value must be a string or a number", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithTextThatIsNotBase64ForDecodeFromBase64_ShouldBeAnError(TestType testType)
        {
            // A length one more than a multiple of four can't be Base64 with or without padding, and padding that's
            // given has to be complete.

            foreach (var text in new[] { "not base64!", "aGVsbG8gd", "aGVsbA=", "aGVsbG8=x" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#decodeFromBase64('{text}')\" }}");

                error.Message.Should().Be("Call to method 'decodeFromBase64' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to decode '{text}' from Base64 with method 'decodeFromBase64', it isn't valid Base64", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithStandardAndUrlSafeBase64MixedForDecodeFromBase64_ShouldBeAnError(TestType testType)
        {
            foreach (var text in new[] { "w7w/w78-", "w7w_w78+" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#decodeFromBase64('{text}')\" }}");

                error.Message.Should().Be("Call to method 'decodeFromBase64' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to decode '{text}' from Base64 with method 'decodeFromBase64', it mixes the '+' and '/' of standard Base64 with the '-' and '_' of URL-safe Base64", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithValueThatIsNotADateTimeForDateMethods_ShouldBeAnErrorNamingTheReason(TestType testType)
        {
            foreach (var (method, name, message) in new[]
            {
                ("formatDateTime('not a date', 'yyyy')", "formatDateTime", "Unable to format date time, the value 'not a date' is not a valid date time"),
                ("formatDateTime(42, 'yyyy')", "formatDateTime", "Unable to format date time, the value must be a date time string but was a number"),
                ("addDays('not a date', 1)", "addDays", "Unable to add days to date time, the value 'not a date' is not a valid date time"),
                ("addMonths($.items, 1)", "addMonths", "Unable to add months to date time, the value must be a date time string but was an array"),
                ("addHours('0001-01-01T00:00:00+05:00', 1)", "addHours", "Unable to add hours to date time, the value '0001-01-01T00:00:00+05:00' is not a valid date time: The UTC representation of the date '0001-01-01T00:00:00+05:00' falls outside the year range 1-9999")
            })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}\" }}");

                error.Message.Should().Be($"Call to method '{name}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains(message, error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithDateMethodResultOutsideOfSupportedRange_ShouldBeAnError(TestType testType)
        {
            foreach (var (method, name, message) in new[]
            {
                ("addDays('9999-12-31T00:00:00', 1)", "addDays", "Unable to add 1 days to date time '9999-12-31T00:00:00.0000000', the result is outside of the supported range of date times"),
                ("addYears('0001-06-01T00:00:00Z', -1)", "addYears", "Unable to add -1 years to date time '0001-06-01T00:00:00.0000000Z', the result is outside of the supported range of date times"),
                ("addYears('2024-01-15T10:30:00', 1.5)", "addYears", "Unable to add 1.5 years to date time, years must be a whole number")
            })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}\" }}");

                error.Message.Should().Be($"Call to method '{name}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains(message, error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithMalformedEscapeForDecodeFromUrl_ShouldBeAnErrorNamingIt(TestType testType)
        {
            foreach (var (text, position, escape) in new[] { ("a%G1", 1, "%G1"), ("ab%4", 2, "%4"), ("abc%", 3, "%") })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#decodeFromUrl('{text}')\" }}");

                error.Message.Should().Be("Call to method 'decodeFromUrl' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to decode '{text}' from a URL with method 'decodeFromUrl', the '%' at position {position} must be followed by two hexadecimal digits but was '{escape}'", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithBytesThatAreNotUtf8ForDecodingMethods_ShouldBeAnError(TestType testType)
        {
            // Both decode to the single byte 0xFF, which is never found in UTF-8 text.

            foreach (var (method, text) in new[] { ("decodeFromBase64", "/w=="), ("decodeFromUrl", "%FF") })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}('{text}')\" }}");

                error.Message.Should().Be($"Call to method '{method}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to decode '{text}' with method '{method}', it doesn't decode to UTF-8 text", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithLongTextThatFailsToDecode_ShouldShortenItInTheError(TestType testType)
        {
            var text = new string('a', 60) + "!";

            var error = TransformWithError(testType, $"{{ \"result\": \"#decodeFromBase64('{text}')\" }}");

            Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
            Assert.Contains($"Unable to decode '{new string('a', 50)}...' from Base64", error.InnerException.Message);
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithValueThatIsNotAStringOrNumberForDecodingMethods_ShouldBeAnError(TestType testType)
        {
            foreach (var method in new[] { "decodeFromBase64", "decodeFromUrl" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}($.items)\" }}");

                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to use an array with method '{method}', the value must be a string or a number", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithChunkSizeLessThanOne_ShouldBeAnError(TestType testType)
        {
            foreach (var size in new[] { "0", "-2" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#chunk($.items, {size})\" }}");

                error.Message.Should().Be("Call to method 'chunk' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"chunks of size {size}, the size must be at least 1", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithCountThatIsNotAWholeNumber_ShouldBeAnErrorRatherThanRounded(TestType testType)
        {
            foreach (var (method, argument) in new[] { ("take", "count"), ("skip", "count"), ("chunk", "size") })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}($.items, 1.5)\" }}");

                error.Message.Should().Be($"Call to method '{method}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to use 1.5 as the {argument} for method '{method}', which must be a whole number", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithSetMethodGivenSomethingOtherThanAnArray_ShouldBeAnError(TestType testType)
        {
            foreach (var method in new[] { "union", "intersect", "except" })
            {
                var error = TransformWithError(testType, $"{{ \"result\": \"#{method}($.items, 'text')\" }}");

                error.Message.Should().Be($"Call to method '{method}' caused an exception, check inner exception for details", "because the library method raised an error of its own");
                Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
                Assert.Contains($"Unable to use method '{method}' with a value that isn't an array", error.InnerException.Message);
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithLibraryMethodRaisingJoltError_ShouldNameItByItsAlias(TestType testType)
        {
            var error = TransformWithError(testType, "{ \"#foreach(@x in $.items) into 'doubled'\": \"@x * 2\" }");

            error.Code.Should().Be(ExceptionCode.ExternalMethodInvocationCausedAnException, "because the library method raised an error of its own");
            error.Message.Should().Be("Call to method 'foreach' caused an exception, check inner exception for details", "because a library method is named as it's called in a transformer");
            ((JoltException)error.InnerException).Code.Should().Be(ExceptionCode.UnableToPerformLoopLibraryCallOnNonLoopableToken, "because the library method's own error is kept");
        }
    }
}
