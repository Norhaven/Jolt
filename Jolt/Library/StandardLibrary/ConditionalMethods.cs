using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal sealed class ConditionalMethods
    {
        [JoltLibraryMethod("if")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.AnyOrNull)]
        public static EvaluationResult? If([JoltSupportedTypes(JoltTypes.Boolean | JoltTypes.Null)] object? result, [JoltSupportedTypes(JoltTypes.AnyOrNull)] [LazyEvaluation] Expression trueExpression, [JoltSupportedTypes(JoltTypes.AnyOrNull)] [LazyEvaluation] Expression falseExpression, EvaluationContext context)
        {
            var resolved = context.ResolveValueOrNullOf<object>(result);

            var isTrue = resolved switch
            {
                bool value => value,
                IJsonToken token => token.Type == JsonTokenType.Value && token.AsValue().ValueType == JsonValueType.Boolean && token.AsValue().ToTypeOf<bool>(),
                _ => false
            };

            var expression = isTrue ? trueExpression : falseExpression;

            var evaluationContext = new EvaluationContext(
                context.Mode,
                expression,
                context.JsonContext,
                context.Token,
                context.Scope,
                context.Transform
            );

            return context.JsonContext.ExpressionEvaluator.Evaluate(evaluationContext);
        }

        [JoltLibraryMethod("includeIf", true)]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName)]
        [return: JoltSupportedTypes(JoltTypes.AnyOrNull)]
        public static IJsonToken? IncludeIf([JoltSupportedTypes(JoltTypes.Boolean)] object? result, EvaluationContext context)
        {
            var resolvedToken = context.ResolveValueOrNullOf<object>(result);

            var shouldInclude = resolvedToken switch
            {
                bool include => include,
                IJsonValue value when value.IsBoolean() => value.ToTypeOf<bool>(),
                _ => throw context.CreateExecutionErrorFor<ConditionalMethods>(ExceptionCode.UnableToCompleteIncludeIfLibraryCallDueToNonBooleanCondition, result)
            };

            if (!shouldInclude)
            {
                return default;
            }

            var includedJson = context.Token.CurrentTransformerToken;
            var propertyName = context.Token.ResolvedPropertyName ?? context.Token.PropertyName;
            var currentSource = new SourceToken(0, default);

            // The property name has already been evaluated (it's this call), so only the value is left to evaluate. Without
            // saying so, a name with no 'into' would still be this call's text, which would be evaluated again, endlessly.

            var evaluationToken = new EvaluationToken(propertyName, default, includedJson.Parent, includedJson, currentSource, isPendingValueEvaluation: true).WithOrigin(context.Token.Origin);

            return context.Transform(evaluationToken, context.Scope);
        }
    }
}
