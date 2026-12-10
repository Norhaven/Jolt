namespace Jolt.Testing.Harness.Unit
{
    public sealed class ConcurrencyTests : Testing.Unit.ConcurrencyTests
    {
        protected override IJsonContext CreateContext(TestType testType, JoltOptions options) => new TestContext().CreateJsonContext(testType, options);
    }
}
