namespace Jolt.Testing.Harness.Unit
{
    public sealed class DateTimeCultureTests : Testing.Unit.DateTimeCultureTests
    {
        protected override IJsonContext CreateContext(TestType testType) => new TestContext().CreateJsonContext(testType);
    }
}
