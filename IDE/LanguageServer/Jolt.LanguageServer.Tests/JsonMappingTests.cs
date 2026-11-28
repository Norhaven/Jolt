using Jolt.LanguageServer.Mapping;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;

namespace Jolt.LanguageServer.Tests
{
    public sealed class JsonMappingTests
    {
        [Fact]
        public void Strings_MapEachDecodedCharacterToItsOffset()
        {
            const string text = "{ \"a\\\"b\": \"x\\u0041y\" }";

            var root = (JsonObjectSyntax)JsonSyntaxParser.Parse(text);
            var key = root.Properties[0].Key;
            var value = (JsonStringSyntax)root.Properties[0].Value;

            Assert.Equal("a\"b", key.Value);
            Assert.Equal(new[] { 3, 4, 6, 7 }, key.RawOffsets);
            Assert.Equal("xAy", value.Value);
            Assert.Equal('y', text[value.RawOffsets[2]]);
            Assert.Equal('"', text[value.RawOffsets[3]]);
        }

        [Theory]
        [InlineData("{ \"a\": 1, }", 10)]
        [InlineData("{ \"a\" 1 }", 6)]
        [InlineData("[1, 2", 5)]
        [InlineData("{ \"a\": \"unterminated }", 7)]
        [InlineData("{ /* never closed }", 2)]
        public void InvalidJson_IsReportedAtItsOffset(string text, int offset)
        {
            var ex = Assert.Throws<JsonSyntaxException>(() => JsonSyntaxParser.Parse(text));

            Assert.Equal(offset, ex.Offset);
        }

        [Fact]
        public void Comments_AreSkippedAndRecorded()
        {
            const string text = "// first\n{ /* key */ \"a\": 1 // after\n, \"b\": \"// not a comment\" }";

            var root = (JsonObjectSyntax)JsonSyntaxParser.Parse(text, out var comments);

            Assert.Equal(new[] { "a", "b" }, root.Properties.Select(x => x.Key.Value));
            Assert.Equal("// not a comment", ((JsonStringSyntax)root.Properties[1].Value).Value);
            Assert.Equal(new[] { "// first", "/* key */", "// after" }, comments.Select(x => text.Substring(x.Start, x.End - x.Start)));
        }

        [Fact]
        public void BlankedComments_KeepOffsetsAndLineBreaks()
        {
            const string text = "{ /* a\nb */ \"a\": 1 } // end";

            JsonSyntaxParser.Parse(text, out var comments);
            var blanked = JsonComments.Blank(text, comments);

            Assert.Equal("{     \n     \"a\": 1 }       ", blanked);
            Assert.Equal(1, JsonNode.Parse(blanked)!["a"]!.GetValue<int>());
        }

        [Theory]
        [InlineData("file:///c%3A/t/orders.jolt.json", false)]
        [InlineData("file:///c%3A/t/Orders.JOLT.JSON", false)]
        [InlineData("file:///c%3A/t/orders.jolt.jsonc", true)]
        [InlineData("untitled:Untitled-1", true)]
        public void Comments_AreOnlyAllowedOutsideJoltJsonFiles(string uri, bool allowed)
        {
            Assert.Equal(allowed, JsonComments.AreAllowedIn(uri));
        }

        [Fact]
        public void PathIndex_FindsEveryPathThatSystemTextJsonProduces()
        {
            // Jolt reports paths from System.Text.Json, so every one of them must be found, including names that need quoting.
            const string text = @"{
                ""plain"": ""@x"",
                ""#foreach(@x in $.items) into 'result'"": [ { ""a.b"": ""#valueOf($['c d'])"" }, [ ""nested"" ] ],
                ""it's"": { ""[0]"": 1, ""$"": true, ""with space"": null },
                ""unicode é"": ""value""
            }";

            var index = new JsonPathIndex(JsonSyntaxParser.Parse(text));
            var paths = GetPaths(JsonNode.Parse(text)!).ToList();

            Assert.Equal(11, paths.Count);
            Assert.All(paths, x => Assert.NotNull(index.Find(x)));
        }

        private static IEnumerable<string> GetPaths(JsonNode node)
        {
            yield return node.GetPath();

            var children = node switch
            {
                JsonObject obj => obj.Select(x => x.Value),
                JsonArray array => array,
                _ => Enumerable.Empty<JsonNode?>()
            };

            foreach (var child in children.Where(x => x != null))
            {
                foreach (var path in GetPaths(child!))
                {
                    yield return path;
                }
            }
        }
    }
}
