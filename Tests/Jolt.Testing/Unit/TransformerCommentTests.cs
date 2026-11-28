using System;
using Xunit;

namespace Jolt.Testing.Unit
{
    /// <summary>
    /// Verifies that transformers can be written as JSONC (e.g. in .jolt.jsonc files), with comments that are skipped
    /// when the transformer is read.
    /// </summary>
    public abstract class TransformerCommentTests
    {
        private const string Source = "{ \"name\": \"Jolt\", \"url\": \"http://example.com\" }";

        protected abstract IJsonTransformer<IJsonContext> CreateTransformer(string transformer);

        protected abstract string Normalize(string? json);

        [Fact]
        public void Transformer_WithComments_ShouldTransformAsWithoutThem()
        {
            var withComments = @"// A leading comment
/* A leading block comment */
{
    // The name, copied as is
    ""name"": ""#valueOf($.name)"", /* trailing block comment */
    /*
       Multiple lines
    */
    ""items"": [ 1, /* inline */ 2 ] // after the array
}
// A trailing comment";
            var withoutComments = @"{ ""name"": ""#valueOf($.name)"", ""items"": [ 1, 2 ] }";

            var expected = Normalize(CreateTransformer(withoutComments).Transform(Source));
            var actual = Normalize(CreateTransformer(withComments).Transform(Source));

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void Transformer_WithCommentLikeStrings_ShouldKeepThem()
        {
            var transformer = @"{
    // Strings that look like comments are not comments.
    ""url"": ""#valueOf($.url)"",
    ""literal"": ""http://not/*a comment*/"",
    ""isHttp"": ""#startsWith($.url, 'http://')""
}";

            var actual = Normalize(CreateTransformer(transformer).Transform(Source));
            var expected = Normalize(@"{ ""url"": ""http://example.com"", ""literal"": ""http://not/*a comment*/"", ""isHttp"": true }");

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void Transformer_WithComments_ShouldValidate()
        {
            var transformer = @"{
    // A comment
    ""name"": ""#valueOf($.name)""
}";

            Assert.Empty(CreateTransformer(transformer).Validate());
        }
    }
}
