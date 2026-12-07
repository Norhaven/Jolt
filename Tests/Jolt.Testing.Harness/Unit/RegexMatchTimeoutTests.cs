namespace Jolt.Testing.Harness.Unit
{
    public sealed class RegexMatchTimeoutTests : Testing.Unit.RegexMatchTimeoutTests
    {
        protected override IJsonContext CreateContext(TestType testType, JoltOptions options) => new TestContext().CreateJsonContext(testType, options);
    }
}
