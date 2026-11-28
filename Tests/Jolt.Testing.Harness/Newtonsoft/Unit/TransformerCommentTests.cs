using Jolt.Json.Newtonsoft;

namespace Jolt.Testing.Harness.Newtonsoft.Unit
{
    public sealed class TransformerCommentTests : Jolt.Testing.Unit.TransformerCommentTests
    {
        protected override IJsonTransformer<IJsonContext> CreateTransformer(string transformer) => JoltJsonTransformer.DefaultWith(transformer, null);

        protected override string Normalize(string? json) => JsonToken.Parse(json!)!.ToString()!;
    }
}
