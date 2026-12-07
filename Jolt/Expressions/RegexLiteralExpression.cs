using System.Text.RegularExpressions;

namespace Jolt.Expressions
{
    /// <summary>
    /// Represents a regex literal (e.g. "/^\d{3}$/i"), which can only be the argument for a parameter that takes a
    /// pattern. Its regex is built as it's parsed, so a pattern that isn't valid is reported then.
    /// </summary>
    public sealed class RegexLiteralExpression : Expression
    {
        /// <summary>
        /// Gets the literal as it's written, including its slashes and flags (e.g. "/^\d{3}$/i").
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// Gets the pattern between the literal's slashes, as it's written (e.g. "^\d{3}$").
        /// </summary>
        public string Pattern { get; }

        /// <summary>
        /// Gets the flags after the literal's closing slash (e.g. "i"), or an empty string when there are none.
        /// </summary>
        public string Flags { get; }

        /// <summary>
        /// Gets the regex that the literal describes.
        /// </summary>
        public Regex Regex { get; }

        public RegexLiteralExpression(string text, string pattern, string flags, Regex regex)
        {
            Text = text;
            Pattern = pattern;
            Flags = flags;
            Regex = regex;
        }
    }
}
