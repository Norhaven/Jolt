using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal sealed class BasicMethods
    {
        [JoltLibraryMethod("valueOf")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.AnyOrNull)]
        public static IJsonToken? ValueOf([JoltSupportedTypes(JoltTypes.String)] string path, EvaluationContext context)
        {
            // A path written directly has already been checked by the parser, but it's only text at this point (e.g. "#valueOf('$.a')").

            if (context.JsonContext.QueryPathProvider.IsQueryPath(path) && !context.JsonContext.QueryPathProvider.IsValidQueryPath(path))
            {
                throw JsonPathText.CreateParsingErrorFor<BasicMethods>(context.JsonContext, path);
            }

            // ValueOf will always start a search from the root, other similar methods may search differently.

            return context.JsonContext.QueryPathProvider.SelectNodeAtPath(context.Scope.AvailableClosures, path, JsonQueryMode.StartFromRoot);
        }

        [JoltLibraryMethod("eval", isUnsafe: true)]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.AnyOrNull)]
        public static EvaluationResult? Evaluate([JoltSupportedTypes(JoltTypes.String)] string pathOrLiteral, EvaluationContext context)
        {
            var actualTokens = context.JsonContext.TokenReader.ReadToEnd(pathOrLiteral, context.Mode);

            if (!context.JsonContext.ExpressionParser.TryParseExpression(actualTokens, context.JsonContext, out var expression))
            {
                throw context.CreateExecutionErrorFor<BasicMethods>(ExceptionCode.UnableToParseEvalLibraryCallExpression, pathOrLiteral);
            }

            // The text wasn't known when the statement it's within was checked, so it needs to be held to the same rules here.

            if (context.Token.IsWithinStatementBlock)
            {
                foreach (var statement in StatementRules.FindStatementsWithin(expression))
                {
                    throw context.CreateExecutionErrorFor<BasicMethods>(ExceptionCode.UnableToUseMethodWithinNonRootStatementBlock, statement.Signature.Alias);
                }
            }

            var evaluationContext = new EvaluationContext(
                context.Mode,
                expression,
                context.JsonContext,
                context.Token,
                context.Scope,
                context.Transform);

            // The text isn't in the transformer, so its parts can't be shown in it, though the #eval() call itself can.

            using var evaluating = (context.JsonContext.ExpressionEvaluator as ExpressionEvaluator)?.Observations?.EvaluatingString(default, isPropertyName: false);

            return context.JsonContext.ExpressionEvaluator.Evaluate(evaluationContext);
        }

        [JoltLibraryMethod("nameOf")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName)]
        [return: JoltSupportedTypes(JoltTypes.String | JoltTypes.Null)]
        public static IJsonToken? NameOf([JoltSupportedTypes(JoltTypes.AnyOrNull)] RangeVariable variable, EvaluationContext context)
        {
            return context.CreateTokenFrom(variable.Value?.PropertyName);
        }
    }
}
