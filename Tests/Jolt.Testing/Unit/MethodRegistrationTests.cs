using Jolt.Exceptions;
using Jolt.Library;
using Jolt.Testing.Assertions;
using System.Collections.Generic;
using Xunit;

namespace Jolt.Testing.Unit
{
    public abstract class MethodRegistrationTests
    {
        public static IEnumerable<object[]> GetTestTypes()
        {
            yield return new object[] { TestType.DotNet };
            yield return new object[] { TestType.Newtonsoft };
        }

        protected abstract IJsonContext CreateContext(TestType testType);

        public sealed class RegisteredMethods
        {
            public string Echo(string value) => value;

            public static string StaticEcho(string value) => value;
        }

        public sealed class MethodsWithStandardLibraryAlias
        {
            [JoltExternalMethod("count")]
            public static long CountCharacters(string value) => value.Length;
        }

        private static void AssertConflictsWithStandardLibrary(JoltException exception, string methodName, string alias)
        {
            exception.Code.Should().Be(ExceptionCode.UnableToRegisterMethodWithSameNameAsStandardLibraryMethod, "because a transformer could never call a method with a standard library method's name");
            exception.Message.Should().Be($"Unable to register method '{methodName}' with the name or alias '{alias}', which is the name of a standard library method", "because the message names the method and its alias");
        }

        private void Transform(TestType testType, string transformer, object methodContext, params MethodRegistration[] methods)
        {
            var context = CreateContext(testType).UseTransformer(transformer).UseMethodContext(methodContext).RegisterAllMethods(methods);

            new JoltTransformer<IJsonContext>(context).Transform("{}");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_MethodWithAliasOfStandardLibraryMethod_ShouldThrow(TestType testType)
        {
            var echo = MethodRegistration.FromStaticMethod(typeof(RegisteredMethods), nameof(RegisteredMethods.StaticEcho), "trim");

            var exception = Assert.ThrowsAny<JoltException>(() => Transform(testType, "{ \"result\": \"#StaticEcho('x')\" }", null, echo));

            AssertConflictsWithStandardLibrary(exception, nameof(RegisteredMethods.StaticEcho), "trim");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_MethodWithoutAliasNamedAsStandardLibraryMethod_ShouldThrow(TestType testType)
        {
            var first = MethodRegistration.FromDelegate("first", new System.Func<string, string>(x => x));

            var exception = Assert.ThrowsAny<JoltException>(() => Transform(testType, "{ \"result\": \"#valueOf($.a)\" }", null, first));

            AssertConflictsWithStandardLibrary(exception, "first", "first");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_AttributedMethodWithAliasOfStandardLibraryMethod_ShouldThrow(TestType testType)
        {
            var context = CreateContext(testType).UseTransformer("{ \"result\": \"#count('abc')\" }").RegisterAllMethodsFrom<MethodsWithStandardLibraryAlias>();

            var exception = Assert.ThrowsAny<JoltException>(() => new JoltTransformer<IJsonContext>(context));

            AssertConflictsWithStandardLibrary(exception, nameof(MethodsWithStandardLibraryAlias.CountCharacters), "count");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_MethodWhoseNameDiffersFromStandardLibraryMethodOnlyByCase_ShouldBeAllowed(TestType testType)
        {
            // Method names are case-sensitive, so '#First' is a different method from '#first'.
            var first = MethodRegistration.FromDelegate("First", new System.Func<string, string>(x => x + "!"));
            var context = CreateContext(testType).UseTransformer("{ \"result\": \"#First('x')\" }").RegisterAllMethods(new[] { first });

            var output = new JoltTransformer<IJsonContext>(context).Transform("{}");

            context.JsonTokenReader.Read(output).AsObject()["result"].AsValue().ToTypeOf<string>().Should().Be("x!", "because the method doesn't share a standard library method's name");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_InstanceMethodMissingFromMethodContext_ShouldThrowResolutionError(TestType testType)
        {
            var missing = MethodRegistration.FromInstanceMethod("Missing");

            var exception = Assert.Throws<JoltMethodResolutionException>(() => Transform(testType, "{ \"result\": \"#Missing('x')\" }", new RegisteredMethods(), missing));

            exception.Code.Should().Be(ExceptionCode.UnableToLocateInstanceMethodWithProvidedMethodContext, "because the method context has no method with that name");
            exception.Message.Should().Be($"Unable to locate instance method 'Missing' on type '{typeof(RegisteredMethods).FullName}'", "because the message names the method and the method context's type");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_InstanceMethodWithoutMethodContext_ShouldThrowResolutionError(TestType testType)
        {
            var echo = MethodRegistration.FromInstanceMethod(nameof(RegisteredMethods.Echo));

            var exception = Assert.Throws<JoltMethodResolutionException>(() => Transform(testType, "{ \"result\": \"#Echo('x')\" }", null, echo));

            exception.Code.Should().Be(ExceptionCode.UnableToLocateInstanceMethod, "because an instance method needs a method context");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_StaticMethodMissingFromType_ShouldThrowResolutionError(TestType testType)
        {
            var missing = MethodRegistration.FromStaticMethod(typeof(RegisteredMethods), "Missing");

            var exception = Assert.Throws<JoltMethodResolutionException>(() => Transform(testType, "{ \"result\": \"#Missing('x')\" }", null, missing));

            exception.Code.Should().Be(ExceptionCode.UnableToLocateStaticMethodWithProvidedType, "because the type has no static method with that name");
        }
    }
}
