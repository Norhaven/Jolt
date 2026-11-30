namespace Jolt.Testing.Harness.Unit
{
    public sealed class MethodInvocationErrorTests : Testing.Unit.MethodInvocationErrorTests
    {
        protected override IJsonContext CreateContext(TestType testType) => new TestContext().CreateJsonContext(testType);
    }
}
