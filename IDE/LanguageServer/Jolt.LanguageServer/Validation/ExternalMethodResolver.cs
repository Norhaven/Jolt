using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Library;
using Jolt.Parsing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Jolt.LanguageServer.Validation
{
    /// <summary>
    /// Resolves the standard library along with the external methods that the client says a host application provides.
    /// External methods are only known by name, so each one resolves to a stand-in signature that accepts any number of
    /// arguments and is only valid in a property value (as with every external method). This keeps them from being
    /// reported as unknown, and lets the rest of an expression that calls them be validated.
    /// </summary>
    /// <remarks>
    /// A method in a namespace is given by its qualified name (e.g. "acme.reverse"), and is called by that name, or by
    /// its name alone when no standard library method, method outside of any namespace, or method in another namespace
    /// has it, as Jolt resolves it. Nothing here relies on Jolt's own support for namespaces, since an application may
    /// use an older version of the library.
    /// </remarks>
    internal sealed class ExternalMethodResolver : IMethodReferenceResolver
    {
        // Reading the standard library reflects over the Jolt assembly, so it is done once and shared. Resolving a
        // method only reads from it, which is safe to do from validations running at the same time.
        private static readonly Lazy<MethodReferenceResolver> _standardLibrary =
            new Lazy<MethodReferenceResolver>(() => new MethodReferenceResolver(new MessageProvider(JoltOptions.Default)));

        private readonly Dictionary<string, MethodSignature> _externalMethods = new Dictionary<string, MethodSignature>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> _namespacedMethodsByName = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        public ExternalMethodResolver(IEnumerable<string> externalMethodNames)
        {
            foreach (var name in externalMethodNames)
            {
                _externalMethods[name] = CreateSignature(name);

                var separator = name.LastIndexOf('.');

                if (separator > 0 && separator < name.Length - 1)
                {
                    var alias = name.Substring(separator + 1);

                    if (!_namespacedMethodsByName.TryGetValue(alias, out var qualifiedNames))
                    {
                        _namespacedMethodsByName[alias] = qualifiedNames = new List<string>();
                    }

                    qualifiedNames.Add(name);
                }
            }
        }

        public MethodSignature? GetMethod(string methodName)
        {
            // Jolt doesn't allow registering an external method outside of any namespace with a standard library method's
            // name, and a name alone calls the standard library method before one in a namespace.
            var method = _standardLibrary.Value.GetMethod(methodName) ?? (_externalMethods.TryGetValue(methodName, out var external) ? external : null);

            if (method != null || !_namespacedMethodsByName.TryGetValue(methodName, out var qualifiedNames))
            {
                return method;
            }

            if (qualifiedNames.Count == 1 || !IsAmbiguousNameReported())
            {
                return _externalMethods[qualifiedNames[0]];
            }

            var namespaces = qualifiedNames.Select(x => x.Substring(0, x.Length - methodName.Length - 1)).OrderBy(x => x, StringComparer.Ordinal).ToArray();

            throw new JoltExecutionException(
                ExceptionCode.UnableToCallMethodInMultipleNamespacesWithoutQualifiedName,
                $"Unable to tell which method '#{methodName}' calls, since methods in the namespaces {string.Join(", ", namespaces.Select(x => $"'{x}'"))} all have that name. Call it by its qualified name instead (e.g. '#{namespaces[0]}.{methodName}()')");
        }

        public void RegisterMethods(IEnumerable<MethodRegistration> methodRegistrations, object? methodContext = default)
        {
            throw new NotSupportedException("External methods are provided by name when the resolver is created, since their implementations are not available to the language server.");
        }

        public void Clear()
        {
            _externalMethods.Clear();
            _namespacedMethodsByName.Clear();
        }

        // An older library has neither qualified names nor the code, so it resolves a name alone to any one of the methods.
        private static bool IsAmbiguousNameReported() =>
            Enum.IsDefined(typeof(ExceptionCode), ExceptionCode.UnableToCallMethodInMultipleNamespacesWithoutQualifiedName);

        private static MethodSignature CreateSignature(string name)
        {
            var arguments = new MethodParameter(typeof(object), "arguments", isLazyEvaluated: false, isVariadic: true, isOptional: false, optionalDefaultValue: null, isDelegate: false);

            return new MethodSignature(
                assemblyQualifiedTypeName: string.Empty,
                name: name,
                alias: name,
                returnType: typeof(object),
                callType: CallType.Static,
                isSystemMethod: false,
                isValueGenerator: false,
                isAllowedAsPropertyName: false,
                isAllowedAsPropertyValue: true,
                isAllowedAsStatement: false,
                isAllowedAsMatchCase: false,
                isUnsafe: false,
                arguments);
        }
    }
}
