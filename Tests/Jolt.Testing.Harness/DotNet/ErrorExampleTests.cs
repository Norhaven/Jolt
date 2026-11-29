using Jolt.Json.DotNet;

namespace Jolt.Testing.Harness.DotNet
{
    public class ErrorExampleTests : Harness.ErrorExampleTests
    {
        protected override IJsonTransformer<IJsonContext> Create(string transformer) =>
            JoltJsonTransformer.DefaultWith<ErrorExampleTests>(transformer);
    }
}
