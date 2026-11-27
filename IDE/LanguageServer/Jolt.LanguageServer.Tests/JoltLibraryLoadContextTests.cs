using Jolt.LanguageServer.Hosting;
using Jolt.LanguageServer.Mapping;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Jolt.LanguageServer.Tests
{
    public sealed class JoltLibraryLoadContextTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "jolt-library-" + Guid.NewGuid().ToString("N"));

        public JoltLibraryLoadContextTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            // The copied library stays loaded for the rest of the test run, so it can't always be deleted.
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
            }
        }

        private static string IncludedJolt => typeof(Jolt.Structure.IJsonToken).Assembly.Location;

        [Theory]
        [InlineData("3.0.0", null)]
        [InlineData("3.2.1", null)]
        [InlineData("2.5.0", "built for Jolt 3.x")]
        [InlineData("4.0.0", "built for Jolt 3.x")]
        [InlineData("3.0.0.0", null)]
        public void CheckCompatibility_RequiresTheSameMajorVersion(string version, string? expected)
        {
            var error = JoltLibraryLoadContext.CheckCompatibility(Version.Parse(version), new Version(3, 0, 0, 0));

            if (expected is null)
            {
                Assert.Null(error);
            }
            else
            {
                Assert.Contains(expected, error);
            }
        }

        [Fact]
        public void CheckCompatibility_RejectsAnOlderVersionOrNone()
        {
            Assert.Contains("older than the Jolt 3.1.0", JoltLibraryLoadContext.CheckCompatibility(new Version(3, 0, 5), new Version(3, 1, 0)));
            Assert.Contains("can't be read", JoltLibraryLoadContext.CheckCompatibility(null, new Version(3, 0, 0)));
        }

        [Fact]
        public void FindAssembly_AcceptsTheFileOrAFolderThatHasIt()
        {
            var folder = Path.GetDirectoryName(IncludedJolt)!;

            Assert.Equal(IncludedJolt, JoltLibraryLoadContext.FindAssembly(IncludedJolt));
            Assert.Equal(IncludedJolt, JoltLibraryLoadContext.FindAssembly(folder));
            Assert.Null(JoltLibraryLoadContext.FindAssembly(_folder));
            Assert.Null(JoltLibraryLoadContext.FindAssembly(Path.Combine(_folder, "missing.dll")));
        }

        [Fact]
        public void TryCreate_ExplainsWhyALibraryCantBeUsed()
        {
            var notAssembly = Path.Combine(_folder, "Jolt.dll");

            File.WriteAllText(notAssembly, "not an assembly");

            Assert.Null(JoltLibraryLoadContext.TryCreate(_folder, typeof(JoltLanguageServer).Assembly, out var error));
            Assert.Contains("can't be read as a .NET assembly", error);

            Assert.Null(JoltLibraryLoadContext.TryCreate(Path.Combine(_folder, "nope"), typeof(JoltLanguageServer).Assembly, out error));
            Assert.Contains("No Jolt library was found", error);

            var otherAssembly = typeof(Xunit.FactAttribute).Assembly.Location;

            Assert.Null(JoltLibraryLoadContext.TryCreate(otherAssembly, typeof(JoltLanguageServer).Assembly, out error));
            Assert.Contains("not the Jolt library", error);
        }

        [Fact]
        public void TryCreate_RunsTheServerWithTheGivenLibrary()
        {
            var copy = Path.Combine(_folder, "Jolt.dll");

            File.Copy(IncludedJolt, copy);

            var context = JoltLibraryLoadContext.TryCreate(_folder, typeof(JoltLanguageServer).Assembly, out var error);

            Assert.Null(error);
            Assert.NotNull(context);

            var server = context!.LoadFromAssemblyName(typeof(JoltLanguageServer).Assembly.GetName());
            var host = server.GetType(typeof(ServerHost).FullName!, throwOnError: true)!;

            // The server's assembly is loaded again, bound to the copy rather than the included library.
            Assert.NotSame(typeof(JoltLanguageServer).Assembly, server);
            Assert.Null(host.GetMethod(nameof(ServerHost.CheckLibrary))!.Invoke(null, null));
            Assert.Contains(context.Assemblies, x => x.GetName().Name == "Jolt" && string.Equals(x.Location, copy, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(context.Assemblies, x => x.GetName().Name == JoltLibraryLoadContext.JsonAssemblyName);
            Assert.DoesNotContain(context.Assemblies, x => x.GetName().Name == "StreamJsonRpc");

            // Expressions are read for the refactorings by the given library's tokenizer, as they are by the included one.
            const string transformer = "{ \"a\": \"@x?.name->#trim() + #length($.items)\" }";
            var tokens = server.GetType(typeof(ExpressionTokens).FullName!, throwOnError: true)!.GetMethod(nameof(ExpressionTokens.Read))!;
            var read = tokens.Invoke(null, new object[] { transformer, 10 });

            Assert.NotNull(read);
            Assert.Equal(JsonSerializer.Serialize(ExpressionTokens.Read(transformer, 10)), JsonSerializer.Serialize(read));
        }

        [Fact]
        public void DescribeLibrary_SaysWhenTheIncludedLibraryIsUsedInstead()
        {
            var included = ServerHost.DescribeLibrary(null, null);

            Assert.True(included.IsIncluded);
            Assert.Equal(IncludedJolt, included.Path);
            Assert.Matches(@"^\d+\.\d+\.\d+", included.Version);
            Assert.DoesNotContain("+", included.Version);

            var fallback = ServerHost.DescribeLibrary("C:\\nope", "It's missing.");

            Assert.True(fallback.IsIncluded);
            Assert.Equal("It's missing.", fallback.FallbackReason);
            Assert.False(ServerHost.DescribeLibrary("C:\\lib", null).IsIncluded);
        }
    }
}
