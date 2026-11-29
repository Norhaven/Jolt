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

        private void Transform(TestType testType, string transformer, object methodContext, params MethodRegistration[] methods)
        {
            var context = CreateContext(testType).UseTransformer(transformer).UseMethodContext(methodContext).RegisterAllMethods(methods);

            new JoltTransformer<IJsonContext>(context).Transform("{}");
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
