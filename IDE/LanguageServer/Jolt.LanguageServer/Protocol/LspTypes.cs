using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jolt.LanguageServer.Protocol
{
    // The subset of the Language Server Protocol (https://microsoft.github.io/language-server-protocol/) that this
    // server uses. Property names are serialized in camel case, as the protocol requires.

    internal static class LspJson
    {
        public static JsonSerializerOptions Options { get; } = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
    }

    internal sealed class InitializeParams
    {
        public JsonElement? InitializationOptions { get; set; }
    }

    internal sealed class InitializeResult
    {
        public ServerCapabilities Capabilities { get; set; } = new ServerCapabilities();

        public ServerInfo ServerInfo { get; set; } = new ServerInfo();

        /// <summary>
        /// The Jolt library that the server validates and runs transformers with.
        /// </summary>
        public JoltLibraryInfo? JoltLibrary { get; set; }
    }

    internal sealed class JoltLibraryInfo
    {
        public string? Version { get; set; }

        public string? Path { get; set; }

        /// <summary>
        /// Whether it's the library that the server is published with, rather than one given with --jolt-library.
        /// </summary>
        public bool IsIncluded { get; set; }

        /// <summary>
        /// Why the library given with --jolt-library isn't used, when it isn't.
        /// </summary>
        public string? FallbackReason { get; set; }
    }

    internal sealed class ServerCapabilities
    {
        public TextDocumentSyncOptions TextDocumentSync { get; set; } = new TextDocumentSyncOptions();
    }

    internal sealed class TextDocumentSyncOptions
    {
        public bool OpenClose { get; set; } = true;

        /// <summary>
        /// Gets or sets how changes are sent. 1 is full document sync, which keeps the server simple since
        /// transformers are small and every change requires validating the whole document anyway.
        /// </summary>
        public int Change { get; set; } = 1;
    }

    internal sealed class ServerInfo
    {
        public string Name { get; set; } = "Jolt Language Server";

        public string? Version { get; set; }
    }

    internal sealed class TextDocumentIdentifier
    {
        public string Uri { get; set; } = string.Empty;
    }

    internal sealed class TextDocumentItem
    {
        public string Uri { get; set; } = string.Empty;

        public string LanguageId { get; set; } = string.Empty;

        public int Version { get; set; }

        public string Text { get; set; } = string.Empty;
    }

    internal sealed class VersionedTextDocumentIdentifier
    {
        public string Uri { get; set; } = string.Empty;

        public int Version { get; set; }
    }

    internal sealed class DidOpenTextDocumentParams
    {
        public TextDocumentItem TextDocument { get; set; } = new TextDocumentItem();
    }

    internal sealed class DidChangeTextDocumentParams
    {
        public VersionedTextDocumentIdentifier TextDocument { get; set; } = new VersionedTextDocumentIdentifier();

        public List<TextDocumentContentChangeEvent> ContentChanges { get; set; } = new List<TextDocumentContentChangeEvent>();
    }

    internal sealed class TextDocumentContentChangeEvent
    {
        public string Text { get; set; } = string.Empty;
    }

    internal sealed class DidCloseTextDocumentParams
    {
        public TextDocumentIdentifier TextDocument { get; set; } = new TextDocumentIdentifier();
    }

    internal sealed class DidChangeConfigurationParams
    {
        public JsonElement? Settings { get; set; }
    }

    internal sealed class PublishDiagnosticsParams
    {
        public string Uri { get; set; } = string.Empty;

        public int? Version { get; set; }

        public List<Diagnostic> Diagnostics { get; set; } = new List<Diagnostic>();
    }

    internal sealed class Diagnostic
    {
        public Range Range { get; set; } = new Range();

        public DiagnosticSeverity Severity { get; set; }

        public string? Code { get; set; }

        /// <summary>
        /// Gets or sets where the code is explained, which clients show as a link on the code.
        /// </summary>
        public CodeDescription? CodeDescription { get; set; }

        public string Source { get; set; } = "Jolt";

        public string Message { get; set; } = string.Empty;
    }

    internal sealed class CodeDescription
    {
        public string Href { get; set; } = string.Empty;
    }

    internal enum DiagnosticSeverity
    {
        Error = 1,
        Warning = 2,
        Information = 3,
        Hint = 4
    }

    internal sealed class Range
    {
        public Position Start { get; set; } = new Position();

        public Position End { get; set; } = new Position();
    }

    /// <summary>
    /// Represents a zero-based position, where the character is counted in UTF-16 code units (the protocol default).
    /// </summary>
    internal sealed class Position
    {
        public int Line { get; set; }

        public int Character { get; set; }
    }

    /// <summary>
    /// Parameters of the Jolt-specific "jolt/didChangeDocumentContext" notification, which a client sends to describe
    /// what the host application provides to a transformer. Each list is optional: when it is absent (null), the
    /// server does not know what the host provides and so does not report issues that depend on it, such as unknown
    /// methods or transformers. An empty list means that the host provides nothing.
    /// </summary>
    internal sealed class DocumentContextParams
    {
        public TextDocumentIdentifier TextDocument { get; set; } = new TextDocumentIdentifier();

        public List<ExternalMethod>? Methods { get; set; }

        public List<string>? Transformers { get; set; }
    }

    internal sealed class ExternalMethod
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the namespace that the method is scoped to (e.g. "acme"), or null when it isn't in one.
        /// </summary>
        public string? Namespace { get; set; }

        /// <summary>
        /// Gets the name that always calls the method: its name qualified by its namespace (e.g. "acme.reverse"), or
        /// just its name when it isn't in a namespace.
        /// </summary>
        public string QualifiedName => string.IsNullOrEmpty(Namespace) ? Name : $"{Namespace}.{Name}";
    }

    /// <summary>
    /// Parameters of the Jolt-specific "jolt/validate" request, which validates a transformer that isn't open (e.g.
    /// one found in the workspace) and returns its diagnostics, rather than publishing them. The context is given in
    /// the same way as <see cref="DocumentContextParams"/>, and is used for this request only.
    /// </summary>
    internal sealed class ValidateParams
    {
        public TextDocumentIdentifier TextDocument { get; set; } = new TextDocumentIdentifier();

        public string Text { get; set; } = string.Empty;

        public List<ExternalMethod>? Methods { get; set; }

        public List<string>? Transformers { get; set; }
    }
    /// <summary>
    /// Parameters of the Jolt-specific "jolt/expressionTokens" request, which reads the Jolt expressions in the JSON
    /// strings at the given offsets of a transformer with the Jolt library's own tokenizer.
    /// </summary>
    internal sealed class ExpressionTokensParams
    {
        public TextDocumentIdentifier TextDocument { get; set; } = new TextDocumentIdentifier();

        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the document offsets, each within the JSON string to read.
        /// </summary>
        public List<int> Offsets { get; set; } = new List<int>();
    }

    /// <summary>
    /// The tokens of the expression in a JSON string. All offsets are document offsets (of the raw JSON text, where an
    /// escape sequence takes several characters), with ends exclusive.
    /// </summary>
    internal sealed class ExpressionTokensResult
    {
        /// <summary>
        /// Gets or sets where the string's text starts, just after its opening quote.
        /// </summary>
        public int Start { get; set; }

        /// <summary>
        /// Gets or sets where the string's text ends, at its closing quote.
        /// </summary>
        public int End { get; set; }

        public bool IsPropertyName { get; set; }

        /// <summary>
        /// Gets or sets whether Jolt reads the string as an expression, rather than as literal text.
        /// </summary>
        public bool IsExpression { get; set; }

        public List<ExpressionTokenInfo> Tokens { get; set; } = new List<ExpressionTokenInfo>();

        /// <summary>
        /// Gets or sets why the rest of the expression couldn't be read, after the tokens before the problem.
        /// </summary>
        public ExpressionTokenError? Error { get; set; }
    }

    internal sealed class ExpressionTokenInfo
    {
        /// <summary>
        /// Gets or sets the token's category, as the name of Jolt's ExpressionTokenCategory (e.g. "StartOfMethodCall").
        /// </summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets where the token starts. A piped method call's token covers its pipe operator (e.g. "->#"), and
        /// a property dereference's covers its dot (e.g. ".name" or "?.name").
        /// </summary>
        public int Start { get; set; }

        public int End { get; set; }
    }

    internal sealed class ExpressionTokenError
    {
        public string Message { get; set; } = string.Empty;

        public int Offset { get; set; }
    }
}
