using Jolt.Json.Newtonsoft;

namespace Jolt.Testing.Harness.Newtonsoft
{
    public class ErrorExampleTests : Harness.ErrorExampleTests
    {
        protected override IJsonTransformer<IJsonContext> Create(string transformer) =>
            JoltJsonTransformer.DefaultWith<ErrorExampleTests>(transformer);
    }
}
