using Jolt.Exceptions;
using Jolt.Library;
using Jolt.Parsing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Jolt.Evaluation
{
    public sealed class MethodReferenceResolver : IMethodReferenceResolver
    {
        private readonly MethodSignature[] _standardMethods;
        private readonly List<MethodSignature> _thirdPartyMethods = new List<MethodSignature>();
        private readonly IMessageProvider _messageProvider;
        private ILookup<string, MethodSignature> _availableMethods;

        public MethodReferenceResolver(IMessageProvider messageProvider)
        {
            _standardMethods = Registrar.GetStandardLibraryRegistrations().ToArray();
            _availableMethods = CreateLookup();
            _messageProvider = messageProvider;
        }

        public void Clear()
        {
            _thirdPartyMethods.Clear();
            _availableMethods = CreateLookup();
        }

        public void RegisterMethods(IEnumerable<MethodRegistration> methodRegistrations, object? methodContext = default)
        {
            if (methodRegistrations is null)
            {
                return;
            }

            var methods = Registrar.GetExternalMethodRegistrations(methodRegistrations?.ToArray() ?? Array.Empty<MethodRegistration>(), _messageProvider, methodContext).ToArray();

            foreach (var method in methods)
            {
                if (method.Namespace != null && !IsValidNamespace(method.Namespace))
                {
                    throw _messageProvider.CreateErrorFor<MethodReferenceResolver>(MessageCategory.Execution, ExceptionCode.UnableToRegisterMethodWithInvalidNamespace, method.Name, method.Namespace);
                }

                // A transformer calls a method by its alias (which is its name when it has none), and one outside of any namespace
                // that's also the alias of a standard library method could never be called, so it's reported rather than quietly
                // ignored. A method in a namespace can still be called by its qualified name (e.g. "#acme.padStart()").

                if (method.Namespace is null && _standardMethods.Any(x => string.Equals(x.Alias, method.Alias, StringComparison.Ordinal)))
                {
                    throw _messageProvider.CreateErrorFor<MethodReferenceResolver>(MessageCategory.Execution, ExceptionCode.UnableToRegisterMethodWithSameNameAsStandardLibraryMethod, method.Name, method.Alias);
                }
            }

            _thirdPartyMethods.AddRange(methods);
            _availableMethods = CreateLookup();
        }

        public MethodSignature? GetMethod(string methodName)
        {
            var matchingMethods = _availableMethods[methodName].ToArray();

            if (!matchingMethods.Any())
            {
                return default;
            }

            if (matchingMethods.Length == 1)
            {
                return matchingMethods[0];
            }

            // A name on its own calls a standard library method first, then a method outside of any namespace, and only then
            // a method in a namespace, so that registering a method in a namespace never changes what existing calls do.

            var systemMethod = matchingMethods.FirstOrDefault(x => x.IsSystemMethod);

            if (systemMethod != null)
            {
                return systemMethod;
            }

            var unscopedMethods = matchingMethods.Where(x => x.Namespace is null || x.QualifiedAlias == methodName).ToArray();

            if (unscopedMethods.Length == 1)
            {
                return unscopedMethods[0];
            }

            if (unscopedMethods.Length == 0)
            {
                var namespaces = matchingMethods.Select(x => x.Namespace).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();

                throw _messageProvider.CreateErrorFor<MethodReferenceResolver>(MessageCategory.Execution, ExceptionCode.UnableToCallMethodInMultipleNamespacesWithoutQualifiedName, methodName, string.Join(", ", namespaces.Select(x => $"'{x}'")), $"{namespaces[0]}.{methodName}");
            }

            throw _messageProvider.CreateErrorFor<MethodReferenceResolver>(MessageCategory.Execution, ExceptionCode.EncounteredMultipleNonSystemMethodsWithSameNameOrAlias, methodName);
        }

        /// <summary>
        /// Gets whether a namespace is one or more names of letters and digits, separated by dots (e.g. "acme" or
        /// "acme.orders"), which is how a qualified method name is read in a transformer.
        /// </summary>
        internal static bool IsValidNamespace(string @namespace)
        {
            return @namespace.Split('.').All(x => x.Length > 0 && x.All(char.IsLetterOrDigit));
        }

        // Each method is found by its alias, and a method in a namespace also by its qualified alias (e.g. "acme.padStart").
        private ILookup<string, MethodSignature> CreateLookup()
        {
            var qualified = _thirdPartyMethods.Where(x => x.Namespace != null).Select(x => (Name: x.QualifiedAlias, Method: x));

            return _standardMethods.Concat(_thirdPartyMethods)
                .Select(x => (Name: x.Alias, Method: x))
                .Concat(qualified)
                .ToLookup(x => x.Name, x => x.Method, StringComparer.Ordinal);
        }
    }
}
