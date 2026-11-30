using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Evaluation
{
    public sealed class EvaluationToken
    {
        public static EvaluationToken From(IJsonToken transformer) => new EvaluationToken(default, default, default, transformer);

        public string? PropertyName { get; }
        public string? ResolvedPropertyName { get; set; }
        public IJsonToken? ParentToken { get; }
        public IJsonToken CurrentTransformerToken { get; }
        public SourceToken? CurrentSource { get; }
        public bool IsPendingValueEvaluation { get; }
        public RangeVariable? ParentRangeVariable { get; }
        public string? StatementVariableName { get; }
        public bool IsWithinStatementBlock => StatementVariableName != null;
        public bool IsWithinMatchBlock { get; }
        public int? ParentArrayIndex { get; }

        /// <summary>
        /// Gets or sets where the token is written in the transformer, for evaluation observers, when known.
        /// </summary>
        internal EvaluationOrigin? Origin { get; set; }

        public EvaluationToken(string? propertyName, string? resolvedPropertyName, IJsonToken? parentToken, IJsonToken currentTransformerToken, SourceToken? currentSource = null, bool isPendingValueEvaluation = false, RangeVariable? parentRangeVariable = null, string? statementVariableName = null, bool isWithinMatchBlock = false, int? parentArrayIndex = null)
        {
            PropertyName = propertyName;
            ResolvedPropertyName = resolvedPropertyName;
            ParentToken = parentToken;
            CurrentTransformerToken = currentTransformerToken;
            CurrentSource = currentSource;
            IsPendingValueEvaluation = isPendingValueEvaluation;
            ParentRangeVariable = parentRangeVariable;
            StatementVariableName = statementVariableName;
            IsWithinMatchBlock = isWithinMatchBlock;
            ParentArrayIndex = parentArrayIndex;
        }

        public EvaluationToken(EvaluationToken token, IJsonToken currentTransformerToken, SourceToken? currentSource = null)
            : this(token.PropertyName, token.ResolvedPropertyName, token.ParentToken, currentTransformerToken, currentSource, token.IsPendingValueEvaluation, token.ParentRangeVariable, token.StatementVariableName, token.IsWithinMatchBlock, token.ParentArrayIndex)
        {
            Origin = token.Origin;
        }

        /// <summary>
        /// Sets where the token is written in the transformer, and returns it.
        /// </summary>
        internal EvaluationToken WithOrigin(EvaluationOrigin? origin)
        {
            Origin = origin;

            return this;
        }
    }
}
