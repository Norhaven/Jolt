using Jolt.Structure;
using Jolt.Testing.Assertions;
using System.Collections.Generic;
using System.Globalization;
using Xunit;

namespace Jolt.Testing.Unit
{
    /// <summary>
    /// Verifies that the date methods read and write dates and times the same way whatever the culture of the machine
    /// they run on, as they would otherwise parse e.g. "01/02/2024" as the 1st of February in some cultures and the 2nd
    /// of January in others, and give month names in the machine's language.
    /// </summary>
    public abstract class DateTimeCultureTests
    {
        public static IEnumerable<object[]> GetTestTypes()
        {
            yield return new object[] { TestType.DotNet };
            yield return new object[] { TestType.Newtonsoft };
        }

        protected abstract IJsonContext CreateContext(TestType testType);

        private string TransformWithCulture(TestType testType, string cultureName, string expression)
        {
            var previousCulture = CultureInfo.CurrentCulture;

            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

                var context = CreateContext(testType).UseTransformer($"{{ \"result\": \"{expression}\" }}");
                var output = new JoltTransformer<IJsonContext>(context).Transform("{}");

                return context.JsonTokenReader.Read(output).AsObject()["result"].AsValue().ToTypeOf<string>();
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithAddDaysInAnotherCulture_ShouldParseWithTheInvariantCulture(TestType testType)
        {
            foreach (var culture in new[] { "en-US", "de-DE", "en-GB", "ja-JP" })
            {
                TransformWithCulture(testType, culture, "#addDays('01/02/2024', 1)")
                    .Should().Be("2024-01-03T00:00:00.0000000", $"because the date should be read the same way in the {culture} culture");
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Transform_WithFormatDateTimeInAnotherCulture_ShouldFormatWithTheInvariantCulture(TestType testType)
        {
            foreach (var culture in new[] { "en-US", "de-DE", "fr-FR", "ja-JP" })
            {
                TransformWithCulture(testType, culture, "#formatDateTime('2024-01-15T10:30:00', 'dddd, MMMM d, yyyy')")
                    .Should().Be("Monday, January 15, 2024", $"because names should be given the same way in the {culture} culture");
            }
        }
    }
}
