namespace Jolt.Testing.Harness.Unit
{
    public sealed class EvaluationObserverTests : Testing.Unit.EvaluationObserverTests
    {
        protected override IJsonContext CreateContext(TestType testType, JoltOptions options) => new TestContext().CreateJsonContext(testType, options);
    }
}
