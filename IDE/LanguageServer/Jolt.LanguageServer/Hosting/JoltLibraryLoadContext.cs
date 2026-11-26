using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace Jolt.LanguageServer.Hosting
{
    /// <summary>
    /// Loads the language server with another copy of the Jolt library (such as the version that an application uses)
    /// instead of the one that it's published with. The server's own assembly is loaded again in this context, so that
    /// it binds to that copy, along with Jolt.Json.DotNet, which is built against Jolt and so must be loaded with it.
    /// Everything else (StreamJsonRpc, the framework) is shared with the default context.
    /// </summary>
    /// <remarks>
    /// Nothing here may refer to a Jolt type, since that would load the published copy before this one can be used.
    /// </remarks>
    internal sealed class JoltLibraryLoadContext : AssemblyLoadContext
    {
        public const string JoltAssemblyName = "Jolt";
        public const string JsonAssemblyName = "Jolt.Json.DotNet";

        private readonly string _joltPath;
        private readonly string _libraryDirectory;
        private readonly string _serverDirectory;
        private readonly string _serverAssemblyName;

        private JoltLibraryLoadContext(string joltPath, Assembly serverAssembly)
            : base("Jolt library")
        {
            _joltPath = joltPath;
            _libraryDirectory = Path.GetDirectoryName(joltPath)!;
            _serverDirectory = Path.GetDirectoryName(serverAssembly.Location)!;
            _serverAssemblyName = serverAssembly.GetName().Name!;

            // Anything else that the library needs and the application doesn't have is looked for beside it.
            Resolving += (_, name) =>
            {
                var candidate = Path.Combine(_libraryDirectory, name.Name + ".dll");

                return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
            };
        }

        /// <summary>
        /// Gets the path of the Jolt library that the setting refers to: a Jolt.dll file, or a folder that has one.
        /// </summary>
        public static string? FindAssembly(string path)
        {
            if (File.Exists(path))
            {
                return Path.GetFullPath(path);
            }

            var inFolder = Path.Combine(path, JoltAssemblyName + ".dll");

            return Directory.Exists(path) && File.Exists(inFolder) ? Path.GetFullPath(inFolder) : null;
        }

        /// <summary>
        /// Checks whether a Jolt library can be used in place of the one that the server is built against, returning
        /// why not, or null when it can. A different major version has breaking changes, and an older one may not have
        /// what the server uses.
        /// </summary>
        public static string? CheckCompatibility(Version? libraryVersion, Version referencedVersion)
        {
            if (libraryVersion is null)
            {
                return "Its version can't be read, so it may not be a Jolt library.";
            }

            if (libraryVersion.Major != referencedVersion.Major)
            {
                return $"It's Jolt {Format(libraryVersion)}, but the language server is built for Jolt {referencedVersion.Major}.x, whose methods and validation differ. Use a Jolt {referencedVersion.Major}.x library.";
            }

            // A version without some of its parts (e.g. 3.0.0) is otherwise older than one with them (3.0.0.0).
            if (Normalize(libraryVersion) < Normalize(referencedVersion))
            {
                return $"It's Jolt {Format(libraryVersion)}, which is older than the Jolt {Format(referencedVersion)} that the language server is built against.";
            }

            return null;
        }

        /// <summary>
        /// Creates a context that loads the given Jolt library, or gives why it can't be used.
        /// </summary>
        public static JoltLibraryLoadContext? TryCreate(string path, Assembly serverAssembly, out string? error)
        {
            var joltPath = FindAssembly(path);

            if (joltPath is null)
            {
                error = $"No Jolt library was found at {path}. Set it to a Jolt.dll file, or a folder that has one.";

                return null;
            }

            Version? version;

            try
            {
                var name = AssemblyName.GetAssemblyName(joltPath);

                if (!string.Equals(name.Name, JoltAssemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"{joltPath} is the {name.Name} assembly, not the Jolt library.";

                    return null;
                }

                version = name.Version;
            }
            catch (Exception ex) when (ex is BadImageFormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                error = $"{joltPath} can't be read as a .NET assembly: {ex.Message}";

                return null;
            }

            var referenced = serverAssembly.GetReferencedAssemblies().First(x => x.Name == JoltAssemblyName).Version!;
            var incompatibility = CheckCompatibility(version, referenced);

            if (incompatibility != null)
            {
                error = $"The Jolt library at {joltPath} can't be used. {incompatibility}";

                return null;
            }

            error = null;

            return new JoltLibraryLoadContext(joltPath, serverAssembly);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, JoltAssemblyName, StringComparison.OrdinalIgnoreCase))
            {
                return LoadFromAssemblyPath(_joltPath);
            }

            if (string.Equals(assemblyName.Name, JsonAssemblyName, StringComparison.OrdinalIgnoreCase))
            {
                // The application's copy goes with its Jolt library, if it's beside it, and otherwise the server's.
                var beside = Path.Combine(_libraryDirectory, JsonAssemblyName + ".dll");

                return LoadFromAssemblyPath(File.Exists(beside) ? beside : Path.Combine(_serverDirectory, JsonAssemblyName + ".dll"));
            }

            if (string.Equals(assemblyName.Name, _serverAssemblyName, StringComparison.OrdinalIgnoreCase))
            {
                return LoadFromAssemblyPath(Path.Combine(_serverDirectory, _serverAssemblyName + ".dll"));
            }

            return null;
        }

        private static Version Normalize(Version version) =>
            new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

        private static string Format(Version version) => version.Build >= 0 ? version.ToString(3) : version.ToString();
    }
}
