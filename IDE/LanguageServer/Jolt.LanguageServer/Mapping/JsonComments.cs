using System.Collections.Generic;

namespace Jolt.LanguageServer.Mapping
{
    /// <summary>
    /// Helpers for the comments of JSONC transformers (.jolt.jsonc files).
    /// </summary>
    internal static class JsonComments
    {
        /// <summary>
        /// The file name ending of transformers that may have comments.
        /// </summary>
        public const string JsoncTransformerSuffix = ".jolt.jsonc";

        /// <summary>
        /// Gets whether a transformer's document may have comments: anything but a .jolt.json file, which is strict
        /// JSON. Documents without a known name (e.g. untitled ones) allow them.
        /// </summary>
        public static bool AreAllowedIn(string? uri) =>
            uri is null || !uri.EndsWith(".jolt.json", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Replaces the comments in a document with spaces, keeping line breaks, so that every other character stays at
        /// the same offset. This lets any version of the Jolt library read the text, whether or not it skips comments.
        /// </summary>
        public static string Blank(string text, IReadOnlyList<JsonCommentSpan> comments)
        {
            if (comments.Count == 0)
            {
                return text;
            }

            var chars = text.ToCharArray();

            foreach (var comment in comments)
            {
                for (var i = comment.Start; i < comment.End; i++)
                {
                    if (chars[i] != '\n' && chars[i] != '\r')
                    {
                        chars[i] = ' ';
                    }
                }
            }

            return new string(chars);
        }

        /// <summary>
        /// Replaces the comments in a document with spaces, as <see cref="Blank(string, IReadOnlyList{JsonCommentSpan})"/>
        /// does, leaving text that isn't valid JSON as it is.
        /// </summary>
        public static string Blank(string text)
        {
            try
            {
                JsonSyntaxParser.Parse(text, out var comments);

                return Blank(text, comments);
            }
            catch (JsonSyntaxException)
            {
                return text;
            }
        }
    }
}
