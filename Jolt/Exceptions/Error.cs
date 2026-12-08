using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Jolt.Exceptions
{
    internal static class Error
    {
        private static readonly Dictionary<ExceptionCode, string> _parsingErrorsByCode = new Dictionary<ExceptionCode, string>
        {
            [ExceptionCode.ExpectedTokenButFoundEndOfExpression] = "Unable to continue parsing, expected '{0}' but found end of expression",
            [ExceptionCode.ExpectedTokenButFoundDifferentToken] = "Unable to continue parsing, expected '{0}' but found '{1}' instead",
            [ExceptionCode.UnableToParseParenthesizedExpressionAtPosition] = "Unable to parse parenthesized expression at position '{0}'",
            [ExceptionCode.UnableToCloseParenthesizedExpressionAtPosition] = "Unable to close parenthesized expression at position '{0}'",
            [ExceptionCode.UnableToParseExpressionStartingWithDescription] = "Unable to parse expression starting with '{0}'",
            [ExceptionCode.UnableToUseMultipleRangeOperatorsWithinSameExpression] = "Unable to use multiple range operators within the same range expression",
            [ExceptionCode.UnableToParseRangeExpressionFormatIsInvalid] = "Unable to parse range index expression '{0}', format is invalid",
            [ExceptionCode.UnableToFindMethodImplementation] = "Unable to find method implementation for unknown method '{0}'",
            [ExceptionCode.UnableToCompleteParsingOfPipedMethodCall] = "Expected piped method call but could not complete parsing it",
            [ExceptionCode.ExpectedStartOfMethodCallButFoundDifferentTokenAtPosition] = "Expected a '#' character to begin a piped method but found character '{0}' at position '{1}'",
            [ExceptionCode.ExpectedStringLiteralPropertyNameButFoundDifferentToken] = "The property name must resolve to a string literal surrounded with single quote marks, but found token '{0}' instead",
            [ExceptionCode.UnableToCategorizeTokenAtPosition] = "Unable to categorize token '{0}' at position '{1}'.",
            [ExceptionCode.UnableToLocateExpectedCharactersInExpression] = "Unable to locate expected character(s) in expression",
            [ExceptionCode.UnableToLocateSpecificExpectedCharactersInExpression] = "Unable to locate expected character(s) '{0}' in expression",
            [ExceptionCode.ExpectedBooleanLiteralTokenButFoundUnknownToken] = "Expected a boolean value but found unsupported value '{0}' in expression",
            [ExceptionCode.UnableToParseLambdaExpressionBodyAtPosition] = "Expected a lambda expression body at position '{0}' but found '{1}'",
            [ExceptionCode.ExpectedInKeywordButFoundUnexpectedToken] = "Expected 'in' keyword but found '{0}'",
            [ExceptionCode.UnableToParseEnumerationSourceForVariable] = "Unable to parse enumeration source for variable '{0}'",
            [ExceptionCode.ExpectedRangeVariableAfterSemicolonButFoundTokenInstead] = "Expected range variable declaration after semicolon but found '{0}' instead",
            [ExceptionCode.ExpectedAsKeywordButFoundUnexpectedToken] = "Expected 'as' keyword but found '{0}'",
            [ExceptionCode.UnableToParseVariableAlias] = "Unable to parse variable alias",
            [ExceptionCode.UnableToParseVariableName] = "Unable to parse variable name starting with '@{0}', it needs a single '@' followed by a letter or underscore, and then only letters, digits or underscores",
            [ExceptionCode.UnableToUseJsonPathNameWithoutBracketNotation] = "Unable to parse JSON path '{0}', since the name '{1}' can't follow a dot and needs bracket notation instead (e.g. {2}){3}",
            [ExceptionCode.UnableToParseJsonPath] = "Unable to parse JSON path '{0}', check that it's complete and that any name containing special characters uses bracket notation (e.g. $['some name'])",
            [ExceptionCode.ExpectedZeroOrOneComparisonSymbolsInExpressionButFoundMoreThanOne] = "Expected zero or one comparison operators in expression but found '{0}' instead",
            [ExceptionCode.ExpectedNumericLiteralFollowingNegativeSign] = "Expected numeric literal following negative sign but found '{0}' instead",
            [ExceptionCode.UnableToParseIndexerExpressionAtPosition] = "Unable to parse indexer expression at position '{0}'",
            [ExceptionCode.UnableToCloseIndexerExpressionAtPosition] = "Unable to close indexer expression at position '{0}'",
            [ExceptionCode.UnableToIndexOrSliceVariablePair] = "Unable to index or slice a variable pair, please select either '{0}' or '{1}' but not both together",
            [ExceptionCode.ExpectedIndexOrSliceRangeButFoundOtherExpression] = "Expected an index or slice range but found other expression of type '{0}' instead",
            [ExceptionCode.ExpectedNumericValueOrRangeExpressionButEncounteredTooManyDots] = "Expected a numeric value or range expression but encountered too many '.' characters ({0}) in expression",
            [ExceptionCode.InvalidRangeExpressionFormat] = "Expected a range expression but found an expression with invalid format: '{0}'",
            [ExceptionCode.ExpectedNullCoalescingOperatorButFoundSingleQuestionMark] = "Expected '??' null coalescing operator but found single '?' character instead",
            [ExceptionCode.ExpectedDotAfterQuestionMarkForNullSafePropertyAccessButFoundDifferentToken] = "Expected '.' after '?' for null safe property access but found '{0}' instead",
            [ExceptionCode.UnableToParseArrayLiteralElementAtPosition] = "Unable to parse array literal element at position '{0}'",
            [ExceptionCode.ExpectedDotForRangeOperatorOrNumericPrecisionButFoundDifferentToken] = "Expected '.' character for range operator or numeric precision but found '{0}' instead",
            [ExceptionCode.UnrecognizedNumericLiteralFormat] = "Found unrecognized numeric literal format at token '{0}'",
            [ExceptionCode.UnableToParseRangeIndexExpressionAtPosition] = "Unable to parse range index expression at position '{0}', format is invalid",
            [ExceptionCode.UnableToReduceLiteralFollowedByRangeExpression] = "Unable to reduce literal expression followed by range expression, found literal value '{0}' followed by range operator",
            [ExceptionCode.UnableToReduceRangeVariableFollowedByRangeExpression] = "Unable to reduce range variable expression followed by range expression, found variable '{0}' followed by range operator",
            [ExceptionCode.UnableToReduceMethodCallFollowedByRangeExpression] = "Unable to reduce method call expression followed by range expression, found method call '{0}' followed by range operator",
            [ExceptionCode.ExpectedLogicalAndOperatorButFoundSingleAmpersand] = "Expected '&&' logical AND operator but found single '&' character instead",
            [ExceptionCode.ExpectedLogicalOrOperatorButFoundSinglePipe] = "Expected '||' logical OR operator but found single '|' character instead",
            [ExceptionCode.ExpectedDoubleEqualForEqualityComparisonButFoundSingleEqual] = "Expected '==' equality comparison operator but found single '=' character instead",
            [ExceptionCode.ExpectedIntoKeywordButFoundUnexpectedToken] = "Expected 'into' keyword but found '{0}' instead",
            [ExceptionCode.ExpectedNamedPropertyOrRangeVariableButFoundUnexpectedToken] = "Expected a named property or range variable but found '{0}' instead",
            [ExceptionCode.ExpectedPipedMethodCallAfterArrowOperatorButFoundDifferentToken] = "Expected piped method call after '->' operator but found token '{0}' instead",
            [ExceptionCode.ExpectedZeroOrOneEqualitySymbolsInExpressionButFoundMoreThanOne] = "Expected zero or one equality operators in expression but found '{0}' instead",
            [ExceptionCode.UnableToParseObjectLiteralPropertyNameAtPosition] = "Unable to parse object literal property name at position '{0}'",
            [ExceptionCode.ObjectLiteralPropertyNameMustBeStringAtPosition] = "Object literal property name must be a string at position '{0}'",
            [ExceptionCode.ObjectLiteralPropertyNameCannotBeNullEmptyOrWhitespaceAtPosition] = "Object literal property name cannot be null, empty, or whitespace at position '{0}'",
            [ExceptionCode.UnableToParseObjectLiteralPropertyValueAtPosition] = "Unable to parse object literal property value at position '{0}'",
            [ExceptionCode.UnableToParseMalformedExpression] = "Unable to parse expression '{0}', it may be incomplete or malformed",
            [ExceptionCode.UnexpectedContentAfterExpression] = "Unexpected '{0}' after the end of the expression, which may be missing an operator or have an extra closing bracket",
            [ExceptionCode.ExpectedExpressionAfterOperator] = "Expected an expression after the '{0}' operator",
            [ExceptionCode.ExpectedEndOfInterpolationInStringLiteralButFoundEndOfExpression] = "Expected '}}' to end the expression interpolated in a string literal, but found the end of the expression instead",
            [ExceptionCode.ExpectedExpressionWithinInterpolationInStringLiteral] = "Expected a single expression between '{{' and '}}' in a string literal, but found '{0}' instead",
            [ExceptionCode.UnableToUseSingleClosingBraceInStringLiteral] = "Found a '}}' in a string literal without a '{{' before it, write it as '}}}}' to make it part of the text",
            [ExceptionCode.UnableToEscapeQuoteWithBackslashInStringLiteral] = "A backslash doesn't escape a quote in a string literal, so the quote after '{0}' ends it, write a quote as two quotes ('') to make it part of the text",
            [ExceptionCode.ExpectedRangeAfterInKeywordInArrayPattern] = "Expected a range with '..' after 'in' in an array pattern (e.g. '_ in ..' or '2 in ..^3'), but found '{0}' instead",
            [ExceptionCode.UnableToUseRangeAfterInKeywordOutsideOfArrayPattern] = "Unable to use a range after 'in' for variable '{0}' outside of an array pattern, since only a segment of an array pattern can have a range after 'in' (e.g. '[{0} in ..]')",
            [ExceptionCode.ArrayPatternSegmentBoundsCanNeverMatch] = "The array pattern segment '{0}' can never match an array, since {1}",
            [ExceptionCode.VariableCapturedForEachElementOfArrayPatternSegment] = "The variable '{0}' would be captured once for each element that the array pattern segment '{1}' matches, so only the last element's value would be kept, since the segment can match more than one element",
            [ExceptionCode.UnableToUseArrayPatternSegmentOutsideOfArrayPattern] = "Unable to use the array pattern segment '{0}' outside of an array pattern in #is, since it only describes elements to match",
            [ExceptionCode.ExpectedForwardSlashToEndRegexLiteralButFoundEndOfExpression] = "Expected '/' to end the regex literal '{0}', but found the end of the expression instead",
            [ExceptionCode.UnableToUseFlagInRegexLiteral] = "Unable to use '{0}' as a flag of the regex literal '{1}', since each flag is one of i (ignore case), m (multiline), s (single line), x (ignore pattern whitespace) or n (explicit capture), given once",
            [ExceptionCode.UnableToParseRegexLiteralPattern] = "Unable to parse the pattern of the regex literal '{0}', {1}",
            [ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter] = "Unable to use the regex literal '{0}' here, since a regex literal can only be the argument for a parameter that takes a pattern, such as the pattern of #isRegexMatch or #regexReplace, or be part of a pattern in #is"
        };

        private static readonly Dictionary<ExceptionCode, string> _resolutionErrorsByCode = new Dictionary<ExceptionCode, string>
        {
            [ExceptionCode.UnableToLocateInstanceMethod] = "Unable to locate instance method '{0}' during method resolution, no method context was provided",
            [ExceptionCode.UnableToLocateTypeForStaticMethod] = "Unable to locate defining type '{0}' for method '{1}' during method resolution",
            [ExceptionCode.UnableToLocateStaticMethodWithProvidedType] = "Unable to locate static method '{0}' during method resolution within type '{1}'",
            // Also an execution error, when the method context given at transformation time doesn't have the method.
            [ExceptionCode.UnableToLocateInstanceMethodWithProvidedMethodContext] = "Unable to locate instance method '{0}' on type '{1}'"
        };

        private static readonly Dictionary<ExceptionCode, string> _executionErrorsByCode = new Dictionary<ExceptionCode, string>
        {
            [ExceptionCode.MissingRequiredMethodParameter] = "Method '{0}' is missing a required parameter '{1}' of type '{2}'",
            [ExceptionCode.UnableToApplyChangesToUnsupportedParentToken] = "Unable to apply changes to parent token with unsupported type '{0}'",
            [ExceptionCode.EncounteredMultipleNonSystemMethodsWithSameNameOrAlias] = "Encountered multiple non-system methods with the name or alias '{0}'",
            [ExceptionCode.UnableToEvaluateExpressionWithOperatorAndArguments] = "Unable to evaluate expression '{0} {1} {2}'",
            [ExceptionCode.UnableToEvaluateExpressionWithNullArgument] = "Unable to evaluate expression with operator '{0}' using a null value",
            [ExceptionCode.UnableToEvaluateExpressionWithBooleanArgument] = "Unable to perform math using operator '{0}' on a boolean value",
            [ExceptionCode.UnableToEvaluateExpressionWithOnlyStrings] = "Unable to perform math on strings, found unexpected operator '{0}' in an expression containing only strings",
            [ExceptionCode.UnableToEvaluateExpressionWithMismatchedTypes] = "Unable to perform math with mismatched types in expression '{0} {1} {2}'",
            [ExceptionCode.UnableToConvertValueToInteger] = "Unable to convert value '{0}' to an integer",
            [ExceptionCode.UnableToConvertValueToDecimal] = "Unable to convert value '{0}' to a decimal",
            [ExceptionCode.UnableToConvertValueToBoolean] = "Unable to convert value '{0}' to a boolean",
            [ExceptionCode.UnableToConvertToBestTypeForLiteralValue] = "Unable to convert to best type for literal value '{0}'",
            [ExceptionCode.UnableToUseMethodWithinPropertyName] = "Unable to use method '{0}' within a property name",
            [ExceptionCode.UnableToUseMethodWithinPropertyValue] = "Unable to use method '{0}' within a property value",
            [ExceptionCode.UnableToApplyMethodResultsWithUnknownEvaluationMode] = "Unable to apply results of method invocation for unknown evaluation mode '{0}'",
            [ExceptionCode.UnableToInvokeInstanceMethodWithoutMethodContext] = "Unable to execute external instance method '{0}', no method context was provided",
            [ExceptionCode.UnableToLocateInstanceMethodWithProvidedMethodContext] = "Unable to locate instance method '{0}' on type '{1}'",
            [ExceptionCode.UnableToInvokeMethodWithUnknownCallType] = "Unable to invoke method with unknown call type '{0}'",

            [ExceptionCode.UnableToCompleteIncludeIfLibraryCallDueToNonBooleanCondition] = "Unable to complete #includeIf() call, failed to identify condition value '{0}' as a boolean value",
            [ExceptionCode.UnableToParseEvalLibraryCallExpression] = "Unable to parse expression '{0}' within #eval call as a path or literal value",
            [ExceptionCode.UnableToPerformLoopLibraryCallOnNonLoopableToken] = "Unable to loop using non-enumerable token of type '{0}'",
            [ExceptionCode.UnableToPerformLoopLibraryCallOnNonLoopableSourceToken] = "Unable to loop over non-enumerable source token of type '{0}'",
            [ExceptionCode.UnableToPerformLoopLibraryCallDueToMissingContentTemplate] = "Unable to locate loop content template for unsupported token type '{0}'",
            [ExceptionCode.MethodCallActualParameterCountExceedsFormalParameterCount] = "The number of parameters passed to method '{0}' exceed the allowed amount of '{1}'",
            [ExceptionCode.UnableToPerformLoopLibraryCallDueToInvalidParameter] = "Unable to loop on value '{0}' which is not a path or a variable reference",
            [ExceptionCode.ExpectedLambdaResultToBeBooleanButFoundDifferentToken] = "Expected lambda result to be a boolean value but found '{0}' instead",
            [ExceptionCode.UnableToParsePropertyDereferenceChain] = "Unable to parse property dereference chain, found value '{0}'",
            [ExceptionCode.EncounteredValueInDereferenceChainButExpectedObject] = "Encountered value in dereference chain for property '{0}' but expected object",
            [ExceptionCode.EncounteredNonObjectInDereferenceChainButExpectedObject] = "Encountered non-object in dereference chain for property '{0}' but expected object",
            [ExceptionCode.AttemptedToDereferenceMissingPath] = "Attempted to dereference '{0}' on '{1}', which is null or missing. Use the null-safe '?.' operator to give null instead",
            [ExceptionCode.UnableToRemoveNodeFromNonObjectParent] = "Unable to remove JSON node from non-object parent '{0}'",
            [ExceptionCode.UnableToSetPropertyOnNonObjectReference] = "Unable to set property '{0}' on non-object reference",
            [ExceptionCode.UnableToPerformUsingLibraryCallOnNonArrayToken] = "Unable to perform #using() call with non-array type '{0}'",
            [ExceptionCode.UnableToPerformUsingLibraryCallDueToInvalidParameter] = "Unable to perform #using() call on a source '{0}' that is neither a path or a variable",
            [ExceptionCode.UnableToPerformUsingLibraryCallOnNonObjectToken] = "Unable to perform #using() call on non-object reference of type '{0}'",
            [ExceptionCode.UnableToUseMethodWithinStatementBlock] = "Unable to use method '{0}' as a statement within a 'using' block",
            [ExceptionCode.UnableToUseMethodOutsideOfStatementBlock] = "Unable to use method '{0}' outside of a 'using' block",
            [ExceptionCode.UnableToUseMethodWithinNonRootStatementBlock] = "Unable to use statement method '{0}' within an expression, it may only be an entry in a 'using' block or a statement of #when()",
            [ExceptionCode.UnableToUseNonStatementExpressionWithinStatementBlock] = "Unable to use '{0}' as an entry in a 'using' block, each entry must be a single statement method call",
            [ExceptionCode.UnableToPipeIntoStatementMethod] = "Unable to pipe into statement method '{0}', a statement must be called directly",
            [ExceptionCode.UnableToUseStatementPathThatIsNotDereferenceOfUsingVariable] = "Unable to use statement method '{0}' with this path, it must be a dereference of the 'using' variable '{1}' (e.g. {1}.some.path)",
            [ExceptionCode.UnableToUseStatementMethodWithoutStatements] = "Unable to use statement method '{0}' without at least one statement",
            [ExceptionCode.UnableToEvaluateWhenConditionWithNullValue] = "Unable to evaluate a #when() condition with a null value, consider using the '??' operator to provide a default value",
            [ExceptionCode.AttemptedToIndirectlyModifyVariableWithinUsingBlock] = "Attempted to indirectly modify variable '{0}' within a using block not scoped to it",
            [ExceptionCode.UnableToResolveNewPropertyNameForUnsupportedResultOfType] = "Unable to resolve new property name for unsupported result of type '{0}'",
            [ExceptionCode.ExternalMethodInvocationCausedAnException] = "Call to method '{0}' caused an exception, check inner exception for details",
            [ExceptionCode.UnableToUseLambdaAsArgumentForNonDelegateParameter] = "Call to external method '{0}' attempted to pass a lambda to a non-delegate parameter",
            [ExceptionCode.DelegateParameterRequiresLambdaArgument] = "Call to external method '{0}' contains a delegate parameter '{1}' but was invoked with non-lambda method",
            [ExceptionCode.UnableToConvertJsonArrayToRequiredParameterType] = "Call to external method '{0}' was unable to convert parameter '{1}' from JSON array to required parameter type",
            [ExceptionCode.UnableToConvertToCurrentParameterEnumerableType] = "Call to external method '{0}' was unable to convert parameter '{1}' to the requested IEnumerable<> type",
            [ExceptionCode.UnableToConvertLambdaToRequiredDelegateParameterType] = "Call to external method '{0}' was unable to convert lambda parameter '{1}' to required delegate type '{2}'",
            [ExceptionCode.UnableToConvertToSupportedEnumerableType] = "Call to external method '{0}' was unable to convert returned IEnumerable sequence to a known type",
            [ExceptionCode.AttemptedToIndexOrSliceNullVariableValue] = "Attempted to index or slice into a null value stored in variable '{0}'",
            [ExceptionCode.AttemptedToIndexOrSliceNullPropertyValue] = "Attempted to index or slice into a null or missing value in property '{0}'",
            [ExceptionCode.UnableToIndexOutsideOfBounds] = "Unable to get index '{0}' of {1} with a length of {2}, since it's outside of its bounds",
            [ExceptionCode.UnableToSliceOutsideOfBounds] = "Unable to get range '{0}' of {1} with a length of {2}, since it's outside of its bounds",
            [ExceptionCode.AttemptedToIndexOrSliceNonStringAndNonArrayValue] = "Attempted to index or slice a non-string and non-array value of type '{0}'",
            [ExceptionCode.UnableToEvaluateRangeWithNullIndex] = "Unable to index or slice using a null or missing value, each index needs to be a number",
            [ExceptionCode.UnableToEvaluateRangeWithNonIntegerIndex] = "Unable to evaluate range expression '{0}..{1}' with non-integer index value",
            [ExceptionCode.UnableToEvaluateLogicalExpressionWithNonBooleanArgument] = "Unable to evaluate logical expression operator '{1}' with non-boolean argument of type '{0}'",
            [ExceptionCode.UnableToEvaluateBooleanExpressionWithCurrentOperator] = "Unable to evaluate boolean expression '{0} {1} {2}' with operator '{1}'",
            [ExceptionCode.UnableToEvaluateLogicalNotExpressionWithNonBooleanOperand] = "Unable to evaluate logical NOT expression '!' with non-boolean operand of type '{0}'",
            [ExceptionCode.AttemptedToUseNonStatementMethodWithinWhenLibraryCall] = "Attempted to use method '{0}' that is not a statement as a statement within a #when() library call",
            [ExceptionCode.AttemptedToUseNonMethodExpressionWithinWhenLibraryCall] = "Attempted to use expression '{0}' that is not a statement method call as a statement within a #when() library call",
            [ExceptionCode.UnsafeMethodCallNotAllowed] = "Unsafe method calls are not allowed in the current evaluation mode, unable to call unsafe method '{0}'",
            [ExceptionCode.UnableToLocateReferencedTransformer] = "Unable to locate referenced transformer '{0}' for use within #transformWith() library call",
            [ExceptionCode.AttemptedToUseUndeclaredVariable] = "Attempted to use undeclared variable '{0}'",
            [ExceptionCode.UnableToPerformLibraryCallOnMissingPath] = "Unable to perform library call using missing path '{0}'",
            [ExceptionCode.UnableToPerformLibraryCallOnNullValue] = "Unable to perform library call using a null value, consider using the null-conditional '?->' operator to skip the call or the '??' operator to provide a default value",
            [ExceptionCode.UnableToOrderUnsortableArrayWithoutLambda] = "Unable to order an array containing {0} without a lambda, since only an array of numbers, strings or booleans (along with any nulls) can be ordered by its values. Provide a lambda that selects the value to order each element by",
            [ExceptionCode.UnableToUseMethodWithinMatchBlock] = "Unable to use method '{0}' within a match case block",
            [ExceptionCode.UnableToUseMatchCaseMethodOutsideOfMatchBlock] = "Unable to use match case method '{0}' outside of a match block",
            [ExceptionCode.UnableToEvaluateResultOfGivenExpressionDueToNonBooleanResult] = "Unable to evaluate the result of the #given() expression due to evaluating as non-boolean",
            [ExceptionCode.UnableToEvaluateResultOfMatchCaseExpressionDueToNonBooleanResult] = "Unable to evaluate the result of the case match expression due to evaluating as non-boolean",
            [ExceptionCode.MatchCaseBlockMustBeAnObject] = "Unable to evaluate case block, it must be an object",
            [ExceptionCode.MatchCaseBlockMustBeAnObjectWithExactlyOneProperty] = "Unable to evaluate case block, it must be an object with a single property",
            [ExceptionCode.UnableToParseMatchCaseBlockValueExpression] = "Unable to parse case block value expression '{0}'",
            [ExceptionCode.UnableToDivideByZero] = "Unable to divide by zero, found zero as the right operand of the '{0}' operator",
            [ExceptionCode.UnableToPerformNumericLibraryCallOnNonNumericValue] = "Unable to use method '{0}' with a value that isn't a number, found a value of type '{1}'",
            [ExceptionCode.UnableToRegisterMethodWithSameNameAsStandardLibraryMethod] = "Unable to register method '{0}' with the name or alias '{1}', which is the name of a standard library method. Register it with a different name, or in a namespace (e.g. with JoltExternalMethod's Namespace property or MethodRegistration.WithNamespace) so that transformers call it by its qualified name (e.g. '#acme.{1}()')",
            [ExceptionCode.UnableToUseArrayPatternSegmentOutsideOfArrayPattern] = "Unable to use the array pattern segment '{0}' outside of an array pattern in #is, since it only describes elements to match",
            [ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter] = "Unable to use the regex literal '{0}' here, since a regex literal can only be the argument for a parameter that takes a pattern, such as the pattern of #isRegexMatch or #regexReplace, or be part of a pattern in #is",
            [ExceptionCode.UnableToFinishRegexMatchWithinTimeout] = "Unable to finish matching the pattern '{0}' within the regex match timeout of {1}, which may mean that it backtracks heavily on this text. Simplify the pattern, or set a longer timeout with JoltOptions.WithRegexMatchTimeout",
            [ExceptionCode.UnableToMatchAgainstVariablePropertyOrIndexInPattern] = "Unable to match against a property or index of the variable '{0}' in #is, since only a variable on its own can be part of a pattern, where it captures the value or stands for its declared value. Capture the value and test it with #given instead (e.g. '#is(@value) && #given(@value.total > 100)')",
            [ExceptionCode.UnableToRegisterMethodWithInvalidNamespace] = "Unable to register method '{0}' in the namespace '{1}', since a namespace must be one or more names of letters and digits separated by dots (e.g. 'acme' or 'acme.orders')",
            [ExceptionCode.UnableToCallMethodInMultipleNamespacesWithoutQualifiedName] = "Unable to tell which method '#{0}' calls, since methods in the namespaces {1} all have that name. Call it by its qualified name instead (e.g. '#{2}()')"
        };

        public static JoltException CreateParsingErrorFrom(ExceptionCode code, Exception? innerException, params object[] parameters)
        {
            return BuildExceptionFrom(_parsingErrorsByCode, code, parameters, x => new JoltParsingException(code, x, innerException));
        }

        public static JoltException CreateExecutionErrorFrom(ExceptionCode code, Exception? innerException, params object[] parameters)
        {
            return BuildExceptionFrom(_executionErrorsByCode, code, parameters, x => new JoltExecutionException(code, x, innerException));
        }

        public static JoltException CreateResolutionErrorFrom(ExceptionCode code, string typeName, string methodName, params object[] parameters)
        {
            return BuildExceptionFrom(_resolutionErrorsByCode, code, parameters, x => new JoltMethodResolutionException(code, typeName, methodName, x));
        }

        private static JoltException BuildExceptionFrom(Dictionary<ExceptionCode, string> codeMessages, ExceptionCode code, object[] parameters, Func<string, JoltException> createWith)
        {
            if (!codeMessages.TryGetValue(code, out var messageContent))
            {
                throw new ArgumentOutOfRangeException($"Unable to create error from unsupported exception code '{code}'");
            }

            var message = string.Format(messageContent, parameters);

            return createWith(message);
        }
    }
}
