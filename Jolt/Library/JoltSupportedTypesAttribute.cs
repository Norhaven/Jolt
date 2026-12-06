using System;

namespace Jolt.Library
{
    /// <summary>
    /// Represents the types of value that a library method's parameter accepts, or that the method returns when it's
    /// applied to the return value, as a hint for the editor and the docs rather than something that's enforced when
    /// the method is called, which is left to the method itself.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.ReturnValue)]
    internal sealed class JoltSupportedTypesAttribute : Attribute
    {
        public JoltTypes Types { get; }

        public JoltSupportedTypesAttribute(JoltTypes types)
        {
            Types = types;
        }
    }
}
