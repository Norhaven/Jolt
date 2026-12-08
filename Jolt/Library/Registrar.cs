using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Parsing;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Jolt.Library
{
    internal class Registrar
    {
        public static IEnumerable<MethodSignature> GetStandardLibraryRegistrations()
        {
            var assembly = typeof(Registrar).Assembly;

            return from type in assembly.GetTypes().Where(x => x.GetCustomAttribute<IncludeInStandardLibraryAttribute>() != null)
                   from method in type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                   let attribute = method.GetCustomAttribute<JoltLibraryMethodAttribute>()
                   where attribute != null
                   let validity = method.GetCustomAttribute<MethodIsValidOnAttribute>()
                   let parameters = method.GetParameters().Select(x => new MethodParameter(x.ParameterType, x.Name, x.GetCustomAttribute<LazyEvaluationAttribute>() != null, x.GetCustomAttribute<VariadicEvaluationAttribute>() != null, x.GetCustomAttribute<OptionalParameterAttribute>() != null, x.GetCustomAttribute<OptionalParameterAttribute>()?.DefaultValue, x.ParameterType.IsAllowedDelegate())
                   {
                       // A parameter that names lambda variables without being a lambda parameter takes a value or a lambda.
                       AcceptsLambda = x.ParameterType == typeof(object) && x.GetCustomAttribute<LambdaVariablesAttribute>() != null,
                       AcceptsRegex = x.GetCustomAttribute<JoltSupportedTypesAttribute>()?.Types.HasFlag(JoltTypes.Regex) == true
                   })
                   select new MethodSignature(type.AssemblyQualifiedName, method.Name, attribute.Name, method.ReturnType, CallType.Static, true, attribute.IsValueGenerator, validity.Target.HasFlag(LibraryMethodTarget.PropertyName), validity.Target.HasFlag(LibraryMethodTarget.PropertyValue), validity.Target.HasFlag(LibraryMethodTarget.StatementBlock), validity.Target.HasFlag(LibraryMethodTarget.MatchBlock), attribute.IsUnsafe, parameters.ToArray());
        }

        public static IEnumerable<MethodSignature> GetExternalMethodRegistrations(IEnumerable<MethodRegistration> registrations, IMessageProvider messageProvider, object? methodContext = default)
        {
            return registrations.Select(x => GetExternalMethodRegistration(x, messageProvider, methodContext));
        }

        public static MethodSignature GetExternalMethodRegistration(MethodRegistration registration, IMessageProvider messageProvider, object? methodContext = default)
        {
            return GetUnscopedExternalMethodRegistration(registration, messageProvider, methodContext).WithNamespace(registration.Namespace);
        }

        /// <summary>
        /// Creates the registrations for the methods of a type that have <see cref="JoltExternalMethodAttribute"/>, each
        /// with its alias and namespace.
        /// </summary>
        public static IEnumerable<MethodRegistration> GetAttributedMethodRegistrations(Type type)
        {
            return from method in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
                   let attribute = method.GetCustomAttribute<JoltExternalMethodAttribute>()
                   where attribute != null
                   let registration = method.IsStatic ? MethodRegistration.FromStaticMethod(type, method.Name, attribute.Name) : MethodRegistration.FromInstanceMethod(method.Name, attribute.Name)
                   select registration.WithNamespace(attribute.Namespace);
        }

        private static MethodSignature GetUnscopedExternalMethodRegistration(MethodRegistration registration, IMessageProvider messageProvider, object? methodContext = default)
        {
            if (registration.CallType == CallType.Delegate && registration.MethodDelegate != null)
            {
                var method = registration.MethodDelegate.Method;

                // Unlike type-based registrations, a delegate can't carry Jolt's own parameter attributes, so a params
                // array is what makes its final parameter variadic.
                var parameters = method.GetParameters().Select(x => new MethodParameter(x.ParameterType, x.Name, false, x.GetCustomAttribute<ParamArrayAttribute>() != null, false, null, x.ParameterType.IsAllowedDelegate())).ToArray();

                return new MethodSignature(registration.MethodName, registration.MethodDelegate, method.ReturnType, parameters);
            }

            if (string.IsNullOrWhiteSpace(registration.FullyQualifiedTypeName))
            {
                if (methodContext is null)
                {
                    throw messageProvider.CreateResolutionErrorFor<Registrar>(ExceptionCode.UnableToLocateInstanceMethod, default, registration.MethodName, registration.MethodName);
                }

                var type = methodContext.GetType();
                var method = type.GetMethod(registration.MethodName);

                if (method is null)
                {
                    throw messageProvider.CreateResolutionErrorFor<Registrar>(ExceptionCode.UnableToLocateInstanceMethodWithProvidedMethodContext, type.FullName, registration.MethodName, registration.MethodName, type.FullName);
                }

                var parameters = method.GetParameters().Select(x => new MethodParameter(x.ParameterType, x.Name, false, false, false, null, x.ParameterType.IsAllowedDelegate())).ToArray();

                return new MethodSignature(type?.AssemblyQualifiedName, registration.MethodName, registration.Alias, method?.ReturnType, registration.CallType, false, false, false, true, false, false, false, parameters);
            }
            else
            {
                var type = Type.GetType(registration.FullyQualifiedTypeName);

                if (type is null)
                {
                    throw messageProvider.CreateResolutionErrorFor<Registrar>(ExceptionCode.UnableToLocateTypeForStaticMethod, registration.FullyQualifiedTypeName, registration.MethodName, registration.FullyQualifiedTypeName, registration.MethodName);
                }

                var method = type.GetMethod(registration.MethodName);

                if (method is null)
                {
                    throw messageProvider.CreateResolutionErrorFor<Registrar>(ExceptionCode.UnableToLocateStaticMethodWithProvidedType, type.FullName, registration.MethodName, registration.MethodName, type.FullName);
                }

                var parameters = method.GetParameters().Select(x => new MethodParameter(x.ParameterType, x.Name, false, false, false, null, x.ParameterType.IsAllowedDelegate())).ToArray();

                return new MethodSignature(type.AssemblyQualifiedName, registration.MethodName, registration.Alias, method.ReturnType, registration.CallType, false, false, false, true, false, false, false, parameters);
            }
        }
    }
}
