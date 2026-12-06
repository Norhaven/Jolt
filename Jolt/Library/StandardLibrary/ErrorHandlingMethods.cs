using Jolt.Evaluation;
using Jolt.Expressions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal sealed class ErrorHandlingMethods
    {
        [JoltLibraryMethod("try")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.AnyOrNull)]
        public static IJsonToken? Try([JoltSupportedTypes(JoltTypes.AnyOrNull)] [LazyEvaluation] Expression body, [LambdaVariables("e")] LambdaMethod handleError, EvaluationContext context)
        {
            try
            {
                var evaluationContext = new EvaluationContext(
                    context.Mode,
                    body,
                    context.JsonContext,
                    context.Token,
                    context.Scope,
                    context.Transform);

                var result = context.JsonContext.ExpressionEvaluator.Evaluate(evaluationContext);

                return result.TransformedToken;
            }
            catch (Exception ex)
            {
                var error = new EvaluationError(ex);
                var itemToken = context.CreateTokenFrom(error);
                
                var queries = new QueryMethods(handleError);

                return queries.ExecuteLambda(itemToken, context);
            }
        }
    }
}
