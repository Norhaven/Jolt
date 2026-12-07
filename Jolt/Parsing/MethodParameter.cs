using Jolt.Library;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Parsing
{
    public sealed class MethodParameter
    {
        public Type Type { get; }
        public string Name { get; }
        public bool IsLazyEvaluated { get; }
        public bool IsVariadic { get; }
        public bool IsOptional { get; }
        public object? OptionalDefaultValue { get; }
        public bool IsDelegate { get; }

        /// <summary>
        /// Gets whether a standard library method's parameter that isn't a lambda parameter may also be given a lambda
        /// (e.g. #indexOf's search, which is a value or a condition), which the method is then given as it is.
        /// </summary>
        public bool AcceptsLambda { get; internal set; }

        /// <summary>
        /// Gets whether a standard library method's parameter takes a pattern that may be given as a regex literal
        /// (e.g. #isRegexMatch's pattern), which the method is then given as a <see cref="System.Text.RegularExpressions.Regex"/>.
        /// </summary>
        public bool AcceptsRegex { get; internal set; }

        public MethodParameter(Type type, string name, bool isLazyEvaluated, bool isVariadic, bool isOptional, object? optionalDefaultValue, bool isDelegate)
        {
            Type = type;
            Name = name;
            IsLazyEvaluated = isLazyEvaluated;
            IsVariadic = isVariadic;
            IsOptional = isOptional;
            OptionalDefaultValue = optionalDefaultValue;
            IsDelegate = isDelegate;
        }
    }
}
