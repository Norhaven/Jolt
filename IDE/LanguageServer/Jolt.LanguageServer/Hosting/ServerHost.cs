using Jolt.Json.DotNet;
using Jolt.LanguageServer.Protocol;
using Jolt.LanguageServer.Validation;
using StreamJsonRpc;
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

namespace Jolt.LanguageServer.Hosting
{
    /// <summary>
    /// Runs the language server with whichever Jolt library its assembly was loaded with: the one it's published with,
    /// or another one (see <see cref="JoltLibraryLoadContext"/>). Its methods only take and give strings, so that they
    /// can be called across load contexts.
    /// </summary>
    internal static class ServerHost
    {
        /// <summary>The Jolt library that this copy of the server is bound to.</summary>
        private static Assembly JoltAssembly => typeof(Jolt.Structure.IJsonToken).Assembly;

        /// <summary>
        /// Checks that the Jolt library can validate and run a transformer, returning why not, or null when it can. A
        /// library that's missing what the server uses fails here, rather than on every request.
        /// </summary>
        public static string? CheckLibrary()
        {
            try
            {
                const string transformer = "{ \"a\": \"#valueOf($.a)\" }";

                DocumentValidator.Validate(transformer, new DocumentContext(null, null), ValidationSettings.Default);
                JoltJsonTransformer.DefaultWith(transformer, null, null, null).Transform("{ \"a\": 1 }");

                return null;
            }
            catch (Exception ex)
            {
                return $"The Jolt library at {JoltAssembly.Location} doesn't work with the language server: {ex.GetBaseException().Message}";
            }
        }

        /// <summary>
        /// Describes the Jolt library in use.
        /// </summary>
        public static JoltLibraryInfo DescribeLibrary(string? requestedPath, string? fallbackReason)
        {
            var assembly = JoltAssembly;
            var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3);

            return new JoltLibraryInfo
            {
                // The informational version may end with the commit that it was built from (e.g. "3.0.0+abc123").
                Version = version?.Split('+')[0],
                Path = assembly.Location,
                IsIncluded = requestedPath is null || fallbackReason != null,
                FallbackReason = fallbackReason
            };
        }

        public static async Task<int> RunAsync(string? requestedLibraryPath, string? fallbackReason)
        {
            var input = Console.OpenStandardInput();
            var output = Console.OpenStandardOutput();

            // Standard output carries the protocol, so anything else written to the console goes to standard error,
            // which clients show as the server's log.
            Console.SetOut(Console.Error);

            var library = DescribeLibrary(requestedLibraryPath, fallbackReason);

            Console.Error.WriteLine(library.IsIncluded
                ? $"Using the included Jolt {library.Version} library."
                : $"Using the Jolt {library.Version} library at {library.Path}.");

            if (fallbackReason != null)
            {
                Console.Error.WriteLine(fallbackReason);
            }

            var formatter = new SystemTextJsonFormatter { JsonSerializerOptions = LspJson.Options };

            using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(output, input, formatter));

            // The exit notification ends the process. Disposing the connection from within its own handler would wait
            // for that handler to finish, so the process exits directly instead.
            using var server = new JoltLanguageServer(
                x => rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", x),
                Environment.Exit,
                library: library);

            rpc.AddLocalRpcTarget(server, new JsonRpcTargetOptions { NotifyClientOfEvents = false });
            rpc.StartListening();

            try
            {
                await rpc.Completion.ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is ConnectionLostException || ex is IOException || ex is ObjectDisposedException)
            {
                // The client closed the connection.
            }

            // The connection ended without an exit notification, e.g. because the client process ended.
            return 1;
        }
    }
}
