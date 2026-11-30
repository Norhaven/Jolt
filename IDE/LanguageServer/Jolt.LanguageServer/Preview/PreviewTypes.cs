using Jolt.Exceptions;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;

namespace Jolt.LanguageServer.Preview
{
    /// <summary>
    /// Parameters of the Jolt-specific "jolt/transform" request, which runs a transformer against a preview input file.
    /// </summary>
    internal sealed class TransformParams
    {
        public TransformerDocument Transformer { get; set; } = new TransformerDocument();

        public PreviewInputDocument Input { get; set; } = new PreviewInputDocument();

        /// <summary>
        /// Gets or sets the transformers that the transformer's #transformWith calls name (and those that their calls
        /// name, in turn), which the client has found the files of. They're registered by name while it runs, and use
        /// the same input file's mocks, since they're given the data that the transformer passes to them.
        /// </summary>
        public List<CalledTransformerDocument>? Transformers { get; set; }

        /// <summary>
        /// Gets or sets whether the result includes what each expression evaluated to and how long it took.
        /// </summary>
        public bool IncludeEvaluations { get; set; }
    }

    internal sealed class CalledTransformerDocument
    {
        /// <summary>
        /// Gets or sets the name that #transformWith calls it by.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        public string Uri { get; set; } = string.Empty;

        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the custom methods that the methods files applying to this transformer's own file list.
        /// </summary>
        public List<Protocol.ExternalMethod>? Methods { get; set; }

        /// <summary>
        /// Gets or sets the transformers that the methods files applying to this transformer's own file list.
        /// </summary>
        public List<string>? Transformers { get; set; }
    }

    internal sealed class TransformerDocument
    {
        /// <summary>
        /// Gets or sets the transformer's URI, which identifies the document context (custom methods and transformers)
        /// that the client has sent for it.
        /// </summary>
        public string Uri { get; set; } = string.Empty;

        public string Text { get; set; } = string.Empty;
    }

    internal sealed class PreviewInputDocument
    {
        public string Uri { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value chosen by the client that changes whenever the input file's text does.
        /// </summary>
        public string Revision { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the input file's text. Since input files may be large, the client leaves this out when it has
        /// already sent the text for this revision, and sends it again if the result says that it's required.
        /// </summary>
        public string? Text { get; set; }
    }

    internal static class TransformOutcome
    {
        public const string Success = "success";

        /// <summary>
        /// The transformer has errors, so it wasn't run.
        /// </summary>
        public const string Skipped = "skipped";

        /// <summary>
        /// The input file's text wasn't sent and the server doesn't have this revision of it.
        /// </summary>
        public const string InputRequired = "inputRequired";

        public const string InvalidInput = "invalidInput";

        public const string Error = "error";

        public const string TimedOut = "timedOut";
    }

    internal sealed class TransformResult
    {
        public string Outcome { get; set; } = TransformOutcome.Success;

        public string? Output { get; set; }

        public TransformError? Error { get; set; }

        /// <summary>
        /// Gets or sets the number of errors in the transformer, when it was skipped because of them.
        /// </summary>
        public int? TransformerErrorCount { get; set; }

        public List<string> Warnings { get; set; } = new List<string>();

        public double? ElapsedMilliseconds { get; set; }

        /// <summary>
        /// Gets or sets what each expression evaluated to and how long it took, in document order, when they were asked for.
        /// </summary>
        public List<EvaluationSummary>? Evaluations { get; set; }

        /// <summary>
        /// Gets or sets whether some expressions were left out of <see cref="Evaluations"/>, since there were too many.
        /// </summary>
        public bool? EvaluationsTruncated { get; set; }
    }

    /// <summary>
    /// What an expression, or part of one, evaluated to during a preview's run, combining the times it was evaluated.
    /// </summary>
    internal sealed class EvaluationSummary
    {
        /// <summary>
        /// Gets or sets the document that the expression is in, which is the previewed transformer or one that it called.
        /// </summary>
        public string Uri { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets where the expression is. A whole expression covers its JSON string without the quotes.
        /// </summary>
        public Protocol.Range Range { get; set; } = new Protocol.Range();

        /// <summary>
        /// Gets or sets the kind of expression: "expression" for a whole JSON string, or "methodCall", "variable", "path",
        /// "propertyDereference", "index", "operator", "logicalNot", "arrayLiteral" or "objectLiteral" for a part of one.
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        public bool IsPropertyName { get; set; }

        /// <summary>
        /// Gets or sets how many times it was evaluated (e.g. once for each item of a loop).
        /// </summary>
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets how long it took altogether, including its parts.
        /// </summary>
        public double TotalMilliseconds { get; set; }

        /// <summary>
        /// Gets or sets how long it took altogether, leaving out its parts.
        /// </summary>
        public double SelfMilliseconds { get; set; }

        /// <summary>
        /// Gets or sets the longest that a single evaluation of it took.
        /// </summary>
        public double MaxMilliseconds { get; set; }

        /// <summary>
        /// Gets or sets the first few distinct values it evaluated to, as JSON, cut short when they're long.
        /// </summary>
        public List<string> Values { get; set; } = new List<string>();

        /// <summary>
        /// Gets or sets how many of its evaluations failed, when any did.
        /// </summary>
        public int? ErrorCount { get; set; }

        public string? ErrorCode { get; set; }

        public string? ErrorMessage { get; set; }

        /// <summary>
        /// Gets or sets the errors within the error, outermost first, when it has any. A method call's error says only
        /// which method failed (JLT541), so its inner error is the one that says what went wrong.
        /// </summary>
        public List<TransformError>? InnerErrors { get; set; }
    }

    internal sealed class TransformError
    {
        public string? Code { get; set; }

        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the inner exceptions, outermost first, since the outer one often hides the actual cause.
        /// </summary>
        public List<TransformError> InnerErrors { get; set; } = new List<TransformError>();

        /// <summary>
        /// Describes an exception and each one within it, outermost first, leaving out the reflection errors that only
        /// say a method raised the one within them.
        /// </summary>
        public static List<TransformError> Describe(Exception exception)
        {
            var errors = new List<TransformError>();

            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is TargetInvocationException && current.InnerException != null)
                {
                    continue;
                }

                errors.Add(new TransformError
                {
                    Code = current is JoltException jolt ? GetCode(jolt.Code) : null,
                    Message = current.Message,
                });
            }

            return errors;
        }

        /// <summary>
        /// Gets Jolt's documented code for an exception code (e.g. "JLT562").
        /// </summary>
        private static string GetCode(ExceptionCode code) =>
            typeof(ExceptionCode).GetField(code.ToString())?.GetCustomAttribute<DescriptionAttribute>()?.Description ?? code.ToString();
    }
}
