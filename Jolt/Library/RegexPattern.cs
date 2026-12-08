using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Text.RegularExpressions;

namespace Jolt.Library
{
    /// <summary>
    /// Represents a pattern to match with the match timeout of the transformer's options, as given to a parameter that
    /// takes a pattern: either a regex literal's regex or, for the regex methods, a pattern given as text.
    /// </summary>
    internal readonly struct RegexPattern
    {
        private readonly Regex? _regex;
        private readonly string _pattern;
        private readonly RegexOptions _options;
        private readonly TimeSpan _timeout;

        private RegexPattern(Regex? regex, string pattern, RegexOptions options, TimeSpan timeout)
        {
            _regex = regex;
            _pattern = pattern;
            _options = options;
            _timeout = timeout;
        }

        /// <summary>
        /// Gets the pattern for an argument. A regex literal is given as the regex it describes, built with the default
        /// timeout, so it's used as it is unless the options have another. Anything else is matched through Regex's
        /// static methods, which keep a cache of recent patterns, so that a pattern used for each element of an array
        /// isn't parsed again each time.
        /// </summary>
        public static RegexPattern From(object pattern, EvaluationContext context)
        {
            var timeout = GetMatchTimeout(context);

            if (pattern is Regex regex)
            {
                return new RegexPattern(regex.MatchTimeout == timeout ? regex : null, regex.ToString(), regex.Options, timeout);
            }

            return new RegexPattern(null, context.ResolveArgumentOf<string>(pattern), RegexOptions.None, timeout);
        }

        /// <summary>
        /// Gets the pattern for a regex literal within an array or object pattern in #is, which keeps the literal's pattern
        /// and options rather than its regex.
        /// </summary>
        public static RegexPattern From(string pattern, RegexOptions options, EvaluationContext context)
        {
            return new RegexPattern(null, pattern, options, GetMatchTimeout(context));
        }

        /// <summary>
        /// Gets whether a value is a string that the pattern finds a match in. Any other value never matches, and isn't
        /// converted to text first.
        /// </summary>
        public bool IsMatchForString(IJsonToken? value, EvaluationContext context)
        {
            if (value?.Type != JsonTokenType.Value || value.AsValue().ValueType != JsonValueType.String)
            {
                return false;
            }

            var text = value.AsValue().ToTypeOf<string>();

            return Run(context, x => x.IsMatch(text), (p, o, t) => Regex.IsMatch(text, p, o, t));
        }

        /// <summary>
        /// Matches the pattern with the regex built for it, or with Regex's static methods when there isn't one,
        /// raising an error that names the pattern if it takes longer than the timeout.
        /// </summary>
        public T Run<T>(EvaluationContext context, Func<Regex, T> withRegex, Func<string, RegexOptions, TimeSpan, T> withStaticMethod)
        {
            try
            {
                return _regex is null ? withStaticMethod(_pattern, _options, _timeout) : withRegex(_regex);
            }
            catch (RegexMatchTimeoutException ex)
            {
                throw context.CreateExecutionErrorFor<RegexPattern>(ExceptionCode.UnableToFinishRegexMatchWithinTimeout, ex, _pattern, $"{_timeout.TotalMilliseconds} ms");
            }
        }

        private static TimeSpan GetMatchTimeout(EvaluationContext context)
        {
            // The options are held by Jolt's own evaluator, so another implementation gets the default timeout.

            return context.JsonContext.ExpressionEvaluator is ExpressionEvaluator evaluator
                ? evaluator.Options.RegexMatchTimeout
                : JoltOptions.DefaultRegexMatchTimeout;
        }
    }
}
