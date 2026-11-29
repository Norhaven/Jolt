namespace Jolt.Testing.Harness.Unit
{
    public sealed class MethodRegistrationTests : Testing.Unit.MethodRegistrationTests
    {
        protected override IJsonContext CreateContext(TestType testType) => new TestContext().CreateJsonContext(testType);
    }
}
