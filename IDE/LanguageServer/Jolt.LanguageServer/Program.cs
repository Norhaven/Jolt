using Jolt.LanguageServer.Hosting;
using System;
using System.Threading.Tasks;

namespace Jolt.LanguageServer
{
    /// <summary>
    /// A Language Server Protocol server for Jolt transformers, which validates them with the Jolt library. It
    /// communicates over standard input and output, so any editor with a language client can start and use it.
    /// </summary>
    /// <remarks>
    /// Usage: dotnet Jolt.LanguageServer.dll [--stdio] [--jolt-library &lt;path&gt;]
    ///
    /// With --jolt-library, the server uses the Jolt library at the path (a Jolt.dll file, or a folder that has one)
    /// instead of the one that it's published with, as long as it's compatible. Otherwise it uses its own, and says why
    /// in its log and its initialization result.
    /// </remarks>
    internal static class Program
    {
        public const string LibraryOption = "--jolt-library";

        // Nothing here may refer to a Jolt type, so that another Jolt library can be loaded before the server's own is.
        public static async Task<int> Main(string[] args)
        {
            var requested = GetOption(args, LibraryOption);
            string? fallbackReason = null;

            if (!string.IsNullOrWhiteSpace(requested))
            {
                var context = JoltLibraryLoadContext.TryCreate(requested, typeof(Program).Assembly, out fallbackReason);

                if (context != null)
                {
                    var host = context.LoadFromAssemblyName(typeof(Program).Assembly.GetName()).GetType(typeof(ServerHost).FullName!, throwOnError: true)!;

                    fallbackReason = (string?)host.GetMethod(nameof(ServerHost.CheckLibrary))!.Invoke(null, null);

                    if (fallbackReason is null)
                    {
                        return await ((Task<int>)host.GetMethod(nameof(ServerHost.RunAsync))!.Invoke(null, new object?[] { requested, null })!).ConfigureAwait(false);
                    }
                }

                fallbackReason += " The included Jolt library is used instead.";
            }

            return await ServerHost.RunAsync(string.IsNullOrWhiteSpace(requested) ? null : requested, fallbackReason).ConfigureAwait(false);
        }

        private static string? GetOption(string[] args, string name)
        {
            var index = Array.IndexOf(args, name);

            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
