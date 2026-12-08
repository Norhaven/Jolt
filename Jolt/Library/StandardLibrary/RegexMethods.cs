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
    }
}
