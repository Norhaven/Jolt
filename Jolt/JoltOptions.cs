using Jolt.Evaluation;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Jolt
{
    /// <summary>
    /// Represents options for controlling and/or enhancing the behavior of the Jolt transformer.
    /// </summary>
    public sealed class JoltOptions
    {
        /// <summary>
        /// Gets the default options for Jolt. It defaults to strict error handling but additional 
        /// options may be applied with the provided instance builder methods to change that and/or set other options. 
        /// </summary>
        public static JoltOptions Default => new JoltOptions { ErrorMode = JoltErrorMode.Strict };

        /// <summary>
        /// Gets the regex match timeout that Jolt uses unless another is set with <see cref="WithRegexMatchTimeout"/>, which is one second.
        /// </summary>
        public static TimeSpan DefaultRegexMatchTimeout { get; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Gets the error mode that Jolt will operate under, either strict or loose error handling.
        /// </summary>
        public JoltErrorMode ErrorMode { get; private set; }

        /// <summary>
        /// Gets the logger factory that Jolt will use to include log messages during its execution, if any.
        /// </summary>
        public ILoggerFactory? LoggerFactory { get; private set; }

        /// <summary>
        /// Gets whether logging is enabled for Jolt.
        /// </summary>
        public bool IsLoggingEnabled => LoggerFactory != null;

        /// <summary>
        /// Gets whether execution tracing is enabled for Jolt.
        /// </summary>
        public bool IsExecutionTracingEnabled { get; private set; }

        /// <summary>
        /// Gets whether Jolt should allow evaluations that may be unsafe, such as those 
        /// that could potentially cause unwanted side effects or security vulnerabilities.
        /// </summary>
        public bool AllowUnsafeEvaluations { get; private set; }

        /// <summary>
        /// Gets the observer that Jolt gives each expression it evaluates to, with its result and how long it took, if any.
        /// </summary>
        public IEvaluationObserver? EvaluationObserver { get; private set; }

        /// <summary>
        /// Gets how long a library method may spend matching a regular expression against one value before it stops
        /// with an error, which is <see cref="DefaultRegexMatchTimeout"/> unless set with <see cref="WithRegexMatchTimeout"/>.
        /// It's <see cref="Regex.InfiniteMatchTimeout"/> when matching has no time limit.
        /// </summary>
        public TimeSpan RegexMatchTimeout { get; private set; } = DefaultRegexMatchTimeout;

        private JoltOptions() 
        { 
        }

        /// <summary>
        /// Specifies that Jolt should not let errors stop the execution of the entire transformer.
        /// </summary>
        /// <returns>An instance of <see cref="JoltOptions"/> with the error mode change applied.</returns>
        public JoltOptions WithLooseErrorHandling()
        {
            ErrorMode = JoltErrorMode.Loose;

            return this;
        }

        /// <summary>
        /// Specifies that Jolt should use the provided logger factory to include log messages during its execution.
        /// </summary>
        /// <param name="loggerFactory">The logger factory that should be used for logging.</param>
        /// <returns>An instance of <see cref="JoltOptions"/> with the logger factory applied.</returns>
        public JoltOptions WithLogging(ILoggerFactory loggerFactory)
        {
            LoggerFactory = loggerFactory;

            return this;
        }

        /// <summary>
        /// Specifies that Jolt should allow evaluations that may be unsafe, such as those 
        /// that could potentially cause unwanted side effects or security vulnerabilities.
        /// This setting is false by default and should only be enabled if you are sure that your
        /// use cases are actually safe.
        /// </summary>
        /// <returns>An instance of <see cref="JoltOptions"/> with the unsafe evaluation setting applied.</returns>
        public JoltOptions WithUnsafeAllowed()
        {
            AllowUnsafeEvaluations = true;

            return this;
        }

        /// <summary>
        /// Specifies that Jolt should include detailed tracing information during its execution, 
        /// which can be useful for debugging and understanding the transformation process.
        /// </summary>
        /// <returns>An instance of <see cref="JoltOptions"/> with the execution tracing setting applied.</returns>
        public JoltOptions WithExecutionTracing()
        {
            IsExecutionTracingEnabled = true;

            return this;
        }

        /// <summary>
        /// Specifies an observer that Jolt gives each expression it evaluates to, and each part of one (e.g. a method
        /// call, variable, or operator), with where it is in the transformer, what it evaluated to, and how long it took.
        /// This is meant for tools that show a transformer's intermediate values, and makes transformations slower.
        /// </summary>
        /// <param name="observer">The observer that receives each evaluation.</param>
        /// <returns>An instance of <see cref="JoltOptions"/> with the evaluation observer applied.</returns>
        public JoltOptions WithEvaluationObserver(IEvaluationObserver observer)
        {
            EvaluationObserver = observer ?? throw new ArgumentNullException(nameof(observer));

            return this;
        }

        /// <summary>
        /// Specifies how long a library method, such as #isRegexMatch or #regexReplace, may spend matching a regular
        /// expression against one value before it stops with an error. This guards against a pattern that backtracks
        /// heavily on some text, which could otherwise take minutes or longer to match, such as one written by a user or
        /// taken from the source document. It's one second by default.
        /// </summary>
        /// <param name="timeout">The time allowed for each match, which is positive and less than 24 days, or <see cref="Regex.InfiniteMatchTimeout"/> to have no time limit.</param>
        /// <returns>An instance of <see cref="JoltOptions"/> with the regex match timeout applied.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The timeout is zero, negative (other than <see cref="Regex.InfiniteMatchTimeout"/>), or 24 days or longer.</exception>
        public JoltOptions WithRegexMatchTimeout(TimeSpan timeout)
        {
            // These are the bounds that Regex itself accepts for a match timeout.

            var isInRange = timeout > TimeSpan.Zero && timeout.TotalMilliseconds < int.MaxValue - 1;

            if (!isInRange && timeout != Regex.InfiniteMatchTimeout)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The regex match timeout must be positive and less than 24 days, or Regex.InfiniteMatchTimeout for no time limit.");
            }

            RegexMatchTimeout = timeout;

            return this;
        }
    }
}
