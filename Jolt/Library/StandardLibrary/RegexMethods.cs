using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal static class RegexMethods
    {
        [JoltLibraryMethod("isRegexMatch")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsRegexMatch([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String | JoltTypes.Regex)] object pattern, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateTokenFrom(false);
            }

            var text = resolved switch
            {
                string str => str,
                IJsonValue token when token.AsValue().ValueType == JsonValueType.String => token.AsValue().ToTypeOf<string>(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to perform regex match for unsupported object type '{value?.GetType()}'")
            };

            var regex = RegexPattern.From(pattern, context);

            return context.CreateTokenFrom(regex.Run(context, x => x.IsMatch(text), (p, o, t) => Regex.IsMatch(text, p, o, t)));
        }

        [JoltLibraryMethod("regexReplace")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? RegexReplace([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String | JoltTypes.Regex)] object pattern, [JoltSupportedTypes(JoltTypes.String)] object replacement, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var text = resolved switch
            {
                string str => str,
                IJsonValue token when token.AsValue().ValueType == JsonValueType.String => token.AsValue().ToTypeOf<string>(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to perform regex replace for unsupported object type '{value?.GetType()}'")
            };

            var replacementText = context.ResolveArgumentOf<string>(replacement);

            var regex = RegexPattern.From(pattern, context);

            return context.CreateTokenFrom(regex.Run(context, x => x.Replace(text, replacementText), (p, o, t) => Regex.Replace(text, p, replacementText, o, t)));
        }

        /// <summary>
        /// Represents a pattern to match with the match timeout of the transformer's options.
        /// </summary>
        private readonly struct RegexPattern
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
}
