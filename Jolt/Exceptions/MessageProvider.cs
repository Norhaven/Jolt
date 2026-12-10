using Jolt.Structure;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using System.Threading;

namespace Jolt.Exceptions
{
    public sealed class MessageProvider : IMessageProvider
    {
        private readonly JoltOptions _options;
        private readonly List<ExecutionTraceEntry> _executionTraces = new List<ExecutionTraceEntry>();

        // The open trace scopes, innermost first, of the transformation running in the current flow of execution (which
        // follows a call through async code), so that transformations running at the same time on a shared transformer
        // each have their own. A new list is set for each change, rather than changing a shared one.
        private readonly AsyncLocal<OpenScope?> _openScopes = new AsyncLocal<OpenScope?>();

        public ExecutionTraceScope? CurrentScope => _openScopes.Value?.Scope;

        public ExecutionTraceEntry[] ExecutionTraces
        {
            get
            {
                lock (_executionTraces)
                {
                    return _executionTraces.OrderBy(x => x.ExecutionStartedAtTicks).ToArray();
                }
            }
        }

        public ExecutionTraceEntry[] TakeExecutionTraces()
        {
            lock (_executionTraces)
            {
                var traces = _executionTraces.OrderBy(x => x.ExecutionStartedAtTicks).ToArray();

                _executionTraces.Clear();

                return traces;
            }
        }

        public MessageProvider(JoltOptions options)
        {
            _options = options;
        }

        public JoltException CreateErrorFor<T>(MessageCategory category, ExceptionCode exceptionCode, params object[] parameters)
        {
            return CreateErrorFor<T>(category, exceptionCode, default, parameters);
        }

        public JoltException CreateErrorFor<T>(MessageCategory category, ExceptionCode exceptionCode, Exception? innerException, params object[] parameters)
        {
            var logger = _options.LoggerFactory?.CreateLogger<T>();

            var exception = category switch
            {
                MessageCategory.Parsing => Error.CreateParsingErrorFrom(exceptionCode, innerException, parameters),
                MessageCategory.Execution => Error.CreateExecutionErrorFrom(exceptionCode, innerException, parameters),
                MessageCategory.Resolution => throw new NotSupportedException($"Due to missing relevant type and method information, please use CreateResolutionErrorFor<T> to create resolution errors instead of CreateErrorFor<T>"),
                _ => throw new ArgumentOutOfRangeException(nameof(category), $"Unable to create error for unsupported message category '{category}'"),
            };

            logger?.LogError(exception, "Created error for category {Category}: {Exception}", category, exception);

            return exception;
        }

        public JoltException CreateResolutionErrorFor<T>(ExceptionCode exceptionCode, string typeName, string methodName, params object[] parameters)
        {
            var logger = _options.LoggerFactory?.CreateLogger<T>();

            var exception = Error.CreateResolutionErrorFrom(exceptionCode, typeName, methodName, parameters);

            logger?.LogError(exception, "Created resolution error: {Exception}", exception);

            return exception;
        }

        public void WriteDebugFor<T>(string message, params object[] parameters)
        {
            if (!_options.IsLoggingEnabled)
            {
                return;
            }

            var logger = _options.LoggerFactory?.CreateLogger<T>();

            logger?.LogDebug(message, parameters);
        }

        public void WriteInfoFor<T>(string message, params object[] parameters)
        {
            if (!_options.IsLoggingEnabled)
            {
                return;
            }

            var logger = _options.LoggerFactory?.CreateLogger<T>();

            logger?.LogInformation(message, parameters);
        }

        public void WriteWarningFor<T>(string message, params object[] parameters)
        {
            if (!_options.IsLoggingEnabled)
            {
                return;
            }

            var logger = _options.LoggerFactory?.CreateLogger<T>();

            logger?.LogWarning(message, parameters);
        }

        public void WriteExecutionTraceFor(ExecutionTraceEntry traceEntry)
        {
            if (!_options.IsExecutionTracingEnabled)
            {
                return;
            }

            lock (_executionTraces)
            {
                _executionTraces.Add(traceEntry);
            }
        }

        public ExecutionTraceScope CreateExecutionTraceScope(string? transformerName = default)
        {
            var scope = CurrentScope switch
            {
                null => transformerName is null ? ExecutionTraceScope.CreateRootScopeWith(this) : new ExecutionTraceScope(this, transformerName),
                var x => x.OpenTransformerScopeFor(transformerName)
            };

            _openScopes.Value = new OpenScope(scope, _openScopes.Value);

            return scope;
        }

        public ExecutionTraceScope CreateRootExecutionTraceScope()
        {
            var scope = ExecutionTraceScope.CreateRootScopeWith(this);

            _openScopes.Value = new OpenScope(scope, _openScopes.Value);

            return scope;
        }

        public void RemoveCurrentScope()
        {
            if (_openScopes.Value != null)
            {
                _openScopes.Value = _openScopes.Value.Outer;
            }
        }

        private sealed class OpenScope
        {
            public OpenScope(ExecutionTraceScope scope, OpenScope? outer)
            {
                Scope = scope;
                Outer = outer;
            }

            public ExecutionTraceScope Scope { get; }

            public OpenScope? Outer { get; }
        }
    }
}
