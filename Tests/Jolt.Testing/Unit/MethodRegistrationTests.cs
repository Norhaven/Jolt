using Jolt.Exceptions;
using Jolt.Library;
using Jolt.Testing.Assertions;
using System.Collections.Generic;
using System.Linq;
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

        public sealed class NamespacedMethods
        {
            [JoltExternalMethod("length", Namespace = "acme")]
            public static string CountCharacters(string value) => $"{value.Length} characters";

            [JoltExternalMethod(Namespace = "acme.text")]
            public static string Shout(string value) => value.ToUpperInvariant() + "!";
        }

        public sealed class MethodsWithInvalidNamespace
        {
            [JoltExternalMethod(Namespace = "acme-text")]
            public static string Shout(string value) => value.ToUpperInvariant() + "!";
        }

        private static MethodRegistration Delegate(string name, System.Func<string, string> method, string @namespace = null) =>
            MethodRegistration.FromDelegate(name, method).WithNamespace(@namespace);

        private string TransformToResult(TestType testType, string expression, object methodContext, params MethodRegistration[] methods)
        {
            var context = CreateContext(testType).UseTransformer($"{{ \"result\": \"{expression}\" }}").UseMethodContext(methodContext).RegisterAllMethods(methods);
            var output = new JoltTransformer<IJsonContext>(context).Transform("{ \"text\": \"abc\" }");

            return context.JsonTokenReader.Read(output).AsObject()["result"].AsValue().ToTypeOf<string>();
        }

        private static void AssertConflictsWithStandardLibrary(JoltException exception, string methodName, string alias)
        {
            exception.Code.Should().Be(ExceptionCode.UnableToRegisterMethodWithSameNameAsStandardLibraryMethod, "because a transformer could never call a method with a standard library method's name");
            exception.Message.Should().Be($"Unable to register method '{methodName}' with the name or alias '{alias}', which is the name of a standard library method. Register it with a different name, or in a namespace (e.g. with JoltExternalMethod's Namespace property or MethodRegistration.WithNamespace) so that transformers call it by its qualified name (e.g. '#acme.{alias}()')", "because the message names the method and its alias, and how to keep both");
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

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_NamespacedMethodWithAliasOfStandardLibraryMethod_ShouldBeCalledByQualifiedName(TestType testType)
        {
            var trim = Delegate("trim", x => $"[{x}]", "acme");

            TransformToResult(testType, "#acme.trim(' a ')", null, trim).Should().Be("[ a ]", "because the qualified name calls the method in the namespace");
            TransformToResult(testType, "#trim(' a ')", null, trim).Should().Be("a", "because the name on its own still calls the standard library method");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_AttributedMethodsInNamespaces_ShouldBeCalledByQualifiedOrUnqualifiedName(TestType testType)
        {
            var context = CreateContext(testType)
                .UseTransformer("{ \"qualified\": \"#acme.length($.text)\", \"standard\": \"#length([1, 2])\", \"nested\": \"#acme.text.Shout($.text)\", \"unqualified\": \"#Shout($.text)\" }")
                .RegisterAllMethodsFrom<NamespacedMethods>();

            var output = context.JsonTokenReader.Read(new JoltTransformer<IJsonContext>(context).Transform("{ \"text\": \"abc\" }")).AsObject();

            output["qualified"].AsValue().ToTypeOf<string>().Should().Be("3 characters", "because the attribute's namespace qualifies the method's alias");
            output["standard"].AsValue().ToTypeOf<long>().Should().Be(2, "because the name on its own calls the standard library method");
            output["nested"].AsValue().ToTypeOf<string>().Should().Be("ABC!", "because a namespace may have several parts separated by dots");
            output["unqualified"].AsValue().ToTypeOf<string>().Should().Be("ABC!", "because a namespaced method may be called by its name alone when nothing else has it");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_NamespacedMethod_ShouldBeCalledByNameAloneOrInPipe(TestType testType)
        {
            var shout = Delegate("shout", x => x.ToUpperInvariant(), "acme");

            TransformToResult(testType, "#shout($.text)", null, shout).Should().Be("ABC", "because no other method has the name");
            TransformToResult(testType, "#valueOf($.text)->#acme.shout()", null, shout).Should().Be("ABC", "because a piped call may also use the qualified name");
            TransformToResult(testType, "#valueOf($.text) ->#acme.shout()", null, shout).Should().Be("ABC", "because whitespace may come before the arrow");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_NamespacedAndUnscopedMethodsWithSameName_ShouldCallUnscopedByNameAlone(TestType testType)
        {
            var unscoped = Delegate("shout", x => "unscoped");
            var scoped = Delegate("shout", x => "scoped", "acme");

            TransformToResult(testType, "#shout($.text)", null, scoped, unscoped).Should().Be("unscoped", "because a name on its own calls a method outside of any namespace before one in a namespace");
            TransformToResult(testType, "#acme.shout($.text)", null, scoped, unscoped).Should().Be("scoped", "because the qualified name calls the method in the namespace");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_MethodsWithSameNameInDifferentNamespaces_ShouldRequireQualifiedName(TestType testType)
        {
            var first = Delegate("shout", x => "first", "zeta");
            var second = Delegate("shout", x => "second", "acme");

            TransformToResult(testType, "#zeta.shout($.text)", null, first, second).Should().Be("first", "because the qualified name says which method to call");
            TransformToResult(testType, "#acme.shout($.text)", null, first, second).Should().Be("second", "because the qualified name says which method to call");

            var exception = Assert.ThrowsAny<JoltException>(() => TransformToResult(testType, "#shout($.text)", null, first, second));

            exception.Code.Should().Be(ExceptionCode.UnableToCallMethodInMultipleNamespacesWithoutQualifiedName, "because the name alone could call either method");
            exception.Message.Should().Be("Unable to tell which method '#shout' calls, since methods in the namespaces 'acme', 'zeta' all have that name. Call it by its qualified name instead (e.g. '#acme.shout()')", "because the message names the namespaces and how to qualify the call");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_MethodOutsideOfNamespace_ShouldNotBeCalledByQualifiedName(TestType testType)
        {
            var shout = Delegate("shout", x => x.ToUpperInvariant());

            var exception = Assert.ThrowsAny<JoltException>(() => TransformToResult(testType, "#acme.shout($.text)", null, shout));

            exception.Code.Should().Be(ExceptionCode.UnableToFindMethodImplementation, "because the method isn't in the namespace");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_NamespacedMethodWithNameOfPatternMethod_ShouldBeCalledAsOrdinaryMethod(TestType testType)
        {
            var @is = Delegate("is", x => $"is {x}", "acme");

            TransformToResult(testType, "#acme.is($.text)", null, @is).Should().Be("is abc", "because only the standard library's #is is a pattern match case");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_NamespacedMethodThatThrows_ShouldReportQualifiedName(TestType testType)
        {
            var fail = Delegate("fail", x => throw new System.InvalidOperationException("Failed"), "acme");

            var exception = Assert.ThrowsAny<JoltException>(() => TransformToResult(testType, "#acme.fail($.text)", null, fail));

            exception.Code.Should().Be(ExceptionCode.ExternalMethodInvocationCausedAnException, "because the method threw");
            exception.Message.Contains("'acme.fail'").Should().Be(true, "because the method is named as it's called in the transformer");
        }

        [Theory]
        [InlineData("acme-text")]
        [InlineData(".acme")]
        [InlineData("acme.")]
        [InlineData("acme..text")]
        [InlineData("acme text")]
        public void Register_MethodWithInvalidNamespace_ShouldThrow(string @namespace)
        {
            foreach (var testType in new[] { TestType.DotNet, TestType.Newtonsoft })
            {
                var shout = Delegate("shout", x => x, @namespace);

                var exception = Assert.ThrowsAny<JoltException>(() => TransformToResult(testType, "#shout($.text)", null, shout));

                exception.Code.Should().Be(ExceptionCode.UnableToRegisterMethodWithInvalidNamespace, "because a namespace is names of letters and digits separated by dots");
                exception.Message.Should().Be($"Unable to register method 'shout' in the namespace '{@namespace}', since a namespace must be one or more names of letters and digits separated by dots (e.g. 'acme' or 'acme.orders')", "because the message names the method and its namespace");
            }
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Register_AttributedMethodWithInvalidNamespace_ShouldThrow(TestType testType)
        {
            var context = CreateContext(testType).UseTransformer("{ \"result\": \"#Shout('abc')\" }").RegisterAllMethodsFrom<MethodsWithInvalidNamespace>();

            var exception = Assert.ThrowsAny<JoltException>(() => new JoltTransformer<IJsonContext>(context));

            exception.Code.Should().Be(ExceptionCode.UnableToRegisterMethodWithInvalidNamespace, "because the attribute's namespace isn't valid");
        }

        [Fact]
        public void WithNamespace_ShouldReturnCopyWithNamespace()
        {
            var registration = MethodRegistration.FromStaticMethod(typeof(RegisteredMethods), nameof(RegisteredMethods.StaticEcho), "echo");

            var scoped = registration.WithNamespace("acme");

            scoped.Namespace.Should().Be("acme", "because the copy is in the namespace");
            scoped.Alias.Should().Be("echo", "because the copy keeps the alias");
            registration.Namespace.Should().BeNull("because the original registration is unchanged");
            scoped.WithNamespace(null).Namespace.Should().BeNull("because a null namespace removes it");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Validate_CallsToNamespacedMethods_ShouldHaveNoIssues(TestType testType)
        {
            var trim = Delegate("trim", x => x, "acme");
            var shout = Delegate("shout", x => x, "acme");
            var context = CreateContext(testType)
                .UseTransformer("{ \"a\": \"#acme.trim($.a)\", \"b\": \"#trim($.b)\", \"c\": \"#shout($.c)\", \"d\": \"#valueOf($.d)->#acme.shout()\" }")
                .RegisterAllMethods(new[] { trim, shout });

            new JoltTransformer<IJsonContext>(context).Validate().ToArray().Length.Should().Be(0, "because each call names a method that is registered or in the standard library");
        }

        [Theory]
        [MemberData(nameof(GetTestTypes))]
        public void Validate_CallToMethodInMultipleNamespacesByNameAlone_ShouldReportItAtTheName(TestType testType)
        {
            var expression = "#valueOf($.a) + #shout($.a)";
            var context = CreateContext(testType)
                .UseTransformer($"{{ \"a\": \"{expression}\" }}")
                .RegisterAllMethods(new[] { Delegate("shout", x => x, "acme"), Delegate("shout", x => x, "zeta") });

            var issue = new JoltTransformer<IJsonContext>(context).Validate().Single();
            var span = issue.Span ?? throw new System.InvalidOperationException("The issue should have a span.");

            issue.Code.Should().Be(ExceptionCode.UnableToCallMethodInMultipleNamespacesWithoutQualifiedName, "because the name alone could call either method");
            expression.Substring(span.Start, span.Length).Should().Be("#shout", "because the issue is about the method's name");
        }
    }
}
