using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Jolt.LanguageMetadata
{
    /// <summary>
    /// Reads the standard library method definitions from the Jolt assembly. The attributes involved are internal to Jolt,
    /// so they are matched by name through <see cref="CustomAttributeData"/> rather than by type.
    /// </summary>
    internal static class LibraryMethodReader
    {
        private const string IncludeInStandardLibraryAttribute = "Jolt.Library.IncludeInStandardLibraryAttribute";
        private const string JoltLibraryMethodAttribute = "Jolt.Library.JoltLibraryMethodAttribute";
        private const string MethodIsValidOnAttribute = "Jolt.Library.MethodIsValidOnAttribute";
        private const string OptionalParameterAttribute = "Jolt.Library.OptionalParameterAttribute";
        private const string VariadicEvaluationAttribute = "Jolt.Library.VariadicEvaluationAttribute";
        private const string LazyEvaluationAttribute = "Jolt.Library.LazyEvaluationAttribute";
        private const string LambdaVariablesAttribute = "Jolt.Library.LambdaVariablesAttribute";
        private const string JoltSupportedTypesAttribute = "Jolt.Library.JoltSupportedTypesAttribute";
        private const string EvaluationContextType = "Jolt.Evaluation.EvaluationContext";

        public static List<LibraryMethodMetadata> ReadFrom(Assembly assembly)
        {
            var libraryTypes = assembly
                .GetTypes()
                .Where(x => HasAttribute(x.CustomAttributes, IncludeInStandardLibraryAttribute));

            var methods = new List<LibraryMethodMetadata>();

            foreach (var type in libraryTypes)
            {
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                {
                    var libraryMethod = FindAttribute(method.CustomAttributes, JoltLibraryMethodAttribute);

                    if (libraryMethod is null)
                    {
                        continue;
                    }

                    var arguments = libraryMethod.ConstructorArguments;

                    methods.Add(new LibraryMethodMetadata
                    {
                        Name = (string)arguments[0].Value!,
                        IsValueGenerator = arguments.Count > 1 && (bool)arguments[1].Value!,
                        IsUnsafe = arguments.Count > 2 && (bool)arguments[2].Value!,
                        ReturnTypes = ReadJoltTypes(method.ReturnParameter.CustomAttributes, $"the return value of library method '{(string)arguments[0].Value!}'"),
                        ValidOn = ReadValidOn(method),
                        Parameters = ReadParameters(method, (string)arguments[0].Value!)
                    });
                }
            }

            return methods.OrderBy(x => x.Name, StringComparer.Ordinal).ToList();
        }

        private static List<string> ReadValidOn(MethodInfo method)
        {
            var validOn = FindAttribute(method.CustomAttributes, MethodIsValidOnAttribute);

            if (validOn is null)
            {
                return new List<string>();
            }

            var targetType = validOn.ConstructorArguments[0].ArgumentType;
            var targetValue = Convert.ToInt32(validOn.ConstructorArguments[0].Value);

            return Enum
                .GetValues(targetType)
                .Cast<object>()
                .Select(x => (Name: Enum.GetName(targetType, x)!, Value: Convert.ToInt32(x)))
                .Where(x => x.Value != 0 && (targetValue & x.Value) == x.Value)
                .Select(x => char.ToLowerInvariant(x.Name[0]) + x.Name.Substring(1))
                .ToList();
        }

        private static List<LibraryParameterMetadata> ReadParameters(MethodInfo method, string methodName)
        {
            return method
                .GetParameters()
                .Where(x => x.ParameterType.FullName != EvaluationContextType)
                .Select(x => (Parameter: x, Kind: ToParameterKind(x)))
                .Select(x => new LibraryParameterMetadata
                {
                    Name = x.Parameter.Name!,
                    Kind = x.Kind,
                    LambdaVariables = x.Kind == "lambda" ? ReadLambdaVariables(x.Parameter, methodName) : null,
                    AcceptedTypes = ReadJoltTypes(x.Parameter.CustomAttributes, $"parameter '{x.Parameter.Name}' of library method '{methodName}'"),
                    IsOptional = HasAttribute(x.Parameter.CustomAttributes, OptionalParameterAttribute),
                    IsVariadic = HasAttribute(x.Parameter.CustomAttributes, VariadicEvaluationAttribute),
                    IsLazy = HasAttribute(x.Parameter.CustomAttributes, LazyEvaluationAttribute)
                })
                .ToList();
        }

        private static List<string> ReadLambdaVariables(ParameterInfo parameter, string methodName)
        {
            var lambdaVariables = FindAttribute(parameter.CustomAttributes, LambdaVariablesAttribute);

            if (lambdaVariables is null)
            {
                Console.Error.WriteLine($"warning: lambda parameter '{parameter.Name}' of library method '{methodName}' has no [LambdaVariables] attribute, assuming a single variable");
                return new List<string> { "x" };
            }

            // The attribute takes a params array, which is exposed as a single argument containing the array elements.
            var names = (IEnumerable<CustomAttributeTypedArgument>)lambdaVariables.ConstructorArguments[0].Value!;

            return names.Select(x => (string)x.Value!).ToList();
        }

        /// <summary>
        /// Reads the JoltTypes flags of a [JoltSupportedTypes] attribute, on a parameter or a return value, as the
        /// names of the flags in camel case, or null when there's no such attribute.
        /// </summary>
        private static List<string>? ReadJoltTypes(IEnumerable<CustomAttributeData> attributes, string description)
        {
            var supportedTypes = FindAttribute(attributes, JoltSupportedTypesAttribute);

            if (supportedTypes is null)
            {
                return null;
            }

            var enumType = supportedTypes.ConstructorArguments[0].ArgumentType;
            var remaining = Convert.ToInt64(supportedTypes.ConstructorArguments[0].Value);

            if (remaining == 0)
            {
                Console.Error.WriteLine($"warning: {description} has no types ([JoltSupportedTypes] is None)");
                return new List<string>();
            }

            // The widest named combinations are taken first, so that e.g. Integer | Decimal is given as "number" and
            // everything but null as "any", rather than listing every flag they're made of.

            var flags = Enum
                .GetValues(enumType)
                .Cast<object>()
                .Select(x => (Name: Enum.GetName(enumType, x)!, Value: Convert.ToInt64(x)))
                .Where(x => x.Value != 0)
                .OrderByDescending(x => CountBits(x.Value))
                .ThenBy(x => x.Value);

            var chosen = new List<(string Name, long Value)>();

            foreach (var flag in flags)
            {
                if ((remaining & flag.Value) == flag.Value)
                {
                    chosen.Add(flag);
                    remaining &= ~flag.Value;
                }
            }

            if (remaining != 0)
            {
                Console.Error.WriteLine($"warning: {description} has [JoltSupportedTypes] flags ({remaining}) that JoltTypes doesn't name");
            }

            return chosen
                .OrderBy(x => x.Value & -x.Value)
                .Select(x => char.ToLowerInvariant(x.Name[0]) + x.Name.Substring(1))
                .ToList();
        }

        private static int CountBits(long value)
        {
            var count = 0;

            for (; value != 0; value &= value - 1)
            {
                count++;
            }

            return count;
        }

        private static string ToParameterKind(ParameterInfo parameter)
        {
            var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;

            return type.Name switch
            {
                "LambdaMethod" => "lambda",
                "Enumeration" => "enumeration",
                "VariableAlias" => "variableAlias",
                "RangeVariable" => "rangeVariable",
                "DereferencedPath" => "variablePath",
                "Range" => "range",
                "Expression" => "expression",
                "IJsonObject" => "object",
                "String" => "string",
                _ => "value"
            };
        }

        private static bool HasAttribute(IEnumerable<CustomAttributeData> attributes, string fullName) => FindAttribute(attributes, fullName) != null;

        private static CustomAttributeData? FindAttribute(IEnumerable<CustomAttributeData> attributes, string fullName) =>
            attributes.FirstOrDefault(x => x.AttributeType.FullName == fullName);
    }
}
