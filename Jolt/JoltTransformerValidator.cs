using Jolt.Evaluation;
using Jolt.Evaluation.Matching;
using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using Jolt.Parsing;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Jolt
{
    /// <summary>
    /// Represents a way of using static analysis to validate the correctness of a given JSON transformer without needing actual data to transform.
    /// </summary>
    /// <typeparam name="TContext">The JSON context used in this validation.</typeparam>
    public sealed class JoltTransformerValidator<TContext> where TContext : IJsonContext
    {
        private const string TransformWithMethodName = "transformWith";
        private const string UsingMethodName = "using";
        private const string MatchMethodName = "match";
        private const string IsMethodName = "is";

        private readonly TContext _context;

        // The segments (e.g. "2 in ..^3") of the array patterns in #is, which are the only places a segment can be used.
        private readonly HashSet<ArrayPatternSegmentExpression> _patternSegments = new HashSet<ArrayPatternSegmentExpression>();
        private readonly HashSet<RegexLiteralExpression> _patternRegexLiterals = new HashSet<RegexLiteralExpression>();
        private readonly HashSet<Expression> _patternVariablePropertiesOrIndexes = new HashSet<Expression>();

        /// <summary>
        /// Initializes a new instance of the <see cref="JoltTransformerValidator{TContext}"/> class with the specified JSON context.
        /// </summary>
        /// <param name="context">The JSON context used in this validation.</param>
        public JoltTransformerValidator(TContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Validates the given JSON transformer and returns a sequence of any issues found during validation.
        /// </summary>
        /// <param name="jsonTransformer">The JSON transformer.</param>
        /// <returns>A sequence of validation issues, empty if no issues were found.</returns>
        public IEnumerable<ValidationIssue> Validate(IJsonToken jsonTransformer)
        {
            var rootScope = ValidationScope.Empty;

            return ValidateValue(jsonTransformer, rootScope);
        }

        private IEnumerable<ValidationIssue> ValidateObject(IJsonObject obj, ValidationScope scope)
        {
            var runningScope = scope;

            foreach (var property in obj)
            {
                foreach (var issue in ValidateExpressionProperty(property, runningScope))
                    yield return issue;

                // After each property is validated, update the running scope with any sibling-visible
                // variable it declares so subsequent properties can reference them.

                runningScope = CollectSiblingScope(property, runningScope);
            }
        }

        private IEnumerable<ValidationIssue> ValidateExpressionProperty(IJsonProperty property, ValidationScope scope)
        {
            var isPropertyNameAnExpression = _context.TokenReader.StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(property.PropertyName);
            var valueAlreadyHandled = false;

            if (isPropertyNameAnExpression)
            {
                if (!TryReadAndParseExpression(property.FullPath, property.PropertyName, EvaluationMode.PropertyName, out var nameExpression, out var nameIssue))
                {
                    yield return nameIssue!;
                }
                else if (nameExpression != null)
                {
                    // A standalone range variable on the property name side is a variable declaration
                    // (@varName), not a use — skip the scope check for the name expression itself.

                    if (!(nameExpression is RangeVariableExpression))
                    {
                        foreach (var issue in ValidateExpression(nameExpression, EvaluationMode.PropertyName, scope, property.FullPath))
                            yield return issue;
                    }

                    // Value-generating methods (#foreach, #using, #includeIf, …) own the property value:
                    // they may introduce a child scope for loop or alias variables, and the property value
                    // (template array / statement list / conditional object) must be validated inside that scope.

                    if (nameExpression is MethodCallExpression nameMethodCall && nameMethodCall.Signature.IsValueGenerator)
                    {
                        var childScope = BuildChildScope(nameMethodCall, scope);

                        if (property.Value != null)
                        {
                            var issues = IsUsingBlock(nameMethodCall, out var usingVariableName)
                                ? ValidateStatements(property.Value, usingVariableName!, childScope)
                                : IsSystemMethod(nameMethodCall, MatchMethodName)
                                    ? ValidateMatchCases(property.Value, childScope)
                                    : ValidateValue(property.Value, childScope);

                            foreach (var issue in issues)
                                yield return issue;
                        }

                        valueAlreadyHandled = true;
                    }

                    // The root is covered by the property name check, but any statements within its arguments aren't.

                    foreach (var statement in StatementRules.FindStatementsWithin(nameExpression).Where(x => !ReferenceEquals(x, nameExpression)))
                        yield return StatementOutsideOfUsingBlockIssue(statement, property.FullPath, EvaluationMode.PropertyName);
                }
            }

            // For all other cases (plain nested objects/arrays, string expressions, or non-value-generating
            // property names) let ValidateValue recurse into the property value as appropriate.

            if (!valueAlreadyHandled && property.Value != null)
            {
                foreach (var issue in ValidateValue(property.Value, scope))
                    yield return issue;
            }
        }

        private static bool IsUsingBlock(MethodCallExpression methodCall, out string? usingVariableName)
        {
            usingVariableName = default;

            if (!methodCall.Signature.IsSystemMethod || methodCall.Signature.Alias != UsingMethodName)
            {
                return false;
            }

            usingVariableName = methodCall.ParameterValues.OfType<VariableAliasExpression>().FirstOrDefault()?.AliasVariable.Name;

            return usingVariableName != null;
        }

        private static bool IsSystemMethod(MethodCallExpression methodCall, string alias) =>
            methodCall.Signature.IsSystemMethod && methodCall.Signature.Alias == alias;

        private IEnumerable<ValidationIssue> ValidateMatchCases(IJsonToken cases, ValidationScope scope)
        {
            // Malformed case blocks are reported when the transformer runs, so anything that isn't
            // an array of case objects is only validated as a regular value here.

            if (cases.Type != JsonTokenType.Array)
            {
                foreach (var issue in ValidateValue(cases, scope))
                    yield return issue;

                yield break;
            }

            foreach (var caseBlock in cases.AsArray())
            {
                if (caseBlock.Type != JsonTokenType.Object)
                {
                    foreach (var issue in ValidateValue(caseBlock, scope))
                        yield return issue;

                    continue;
                }

                // A case has a single property, whose name is its condition and whose value is its result. As with
                // #match, which only evaluates the first property, any properties after it are ignored rather than
                // validated, and each is reported.

                var caseProperties = caseBlock.AsObject().ToArray();

                if (caseProperties.Length == 0)
                {
                    continue;
                }

                // Each case gets its own scope, mirroring the variables layer the #match method adds per case,
                // so variables captured by one case's patterns don't carry over into the next case.

                foreach (var issue in ValidateMatchCase(caseProperties[0], scope))
                    yield return issue;

                foreach (var extraProperty in caseProperties.Skip(1))
                    yield return ExtraMatchCasePropertyIssue(extraProperty);
            }
        }

        private static ValidationIssue ExtraMatchCasePropertyIssue(IJsonProperty property) =>
            new ValidationIssue(
                ValidationIssueType.InvalidMatchCase,
                ExceptionCode.MatchCaseBlockMustBeAnObjectWithExactlyOneProperty,
                $"Unable to use the property '{property.PropertyName}' in a case of a #match block, since a case can only have a single property, whose name is its condition (using #is and/or #given) and whose value is its result. Only the first property is used, so move this one into a case of its own.",
                property.FullPath,
                property.PropertyName,
                true);

        private IEnumerable<ValidationIssue> ValidateMatchCase(IJsonProperty property, ValidationScope scope)
        {
            var caseScope = new MatchCaseScope(scope);

            if (_context.TokenReader.StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(property.PropertyName))
            {
                if (!TryReadAndParseExpression(property.FullPath, property.PropertyName, EvaluationMode.PropertyName, out var nameExpression, out var nameIssue))
                {
                    yield return nameIssue!;
                }
                else if (nameExpression != null)
                {
                    foreach (var issue in ValidateMatchCaseCondition(nameExpression, caseScope, property.FullPath))
                        yield return issue;

                    foreach (var statement in StatementRules.FindStatementsWithin(nameExpression).Where(x => !ReferenceEquals(x, nameExpression)))
                        yield return StatementOutsideOfUsingBlockIssue(statement, property.FullPath, EvaluationMode.PropertyName);
                }
            }

            // Any variables captured by the case's patterns are available to its value.

            if (property.Value != null)
            {
                foreach (var issue in ValidateValue(property.Value, caseScope.Scope))
                    yield return issue;
            }
        }

        // Validates a match case condition from left to right, so that the variables captured by an #is pattern
        // are in scope for the rest of the condition (e.g. a following #given) as they are when it's evaluated.

        private IEnumerable<ValidationIssue> ValidateMatchCaseCondition(Expression expression, MatchCaseScope caseScope, string path)
        {
            switch (expression)
            {
                case BinaryExpression binary:
                    foreach (var issue in ValidateMatchCaseCondition(binary.Left, caseScope, path))
                        yield return issue;
                    foreach (var issue in ValidateMatchCaseCondition(binary.Right, caseScope, path))
                        yield return issue;
                    break;

                case LogicalNotExpression not:
                    foreach (var issue in ValidateMatchCaseCondition(not.Operand, caseScope, path))
                        yield return issue;
                    break;

                case MethodCallExpression methodCall when !(methodCall is IndexOrSliceMethodResultExpression) && IsSystemMethod(methodCall, IsMethodName):
                    var captured = new List<string>();

                    foreach (var parameter in methodCall.ParameterValues)
                        CollectPatternVariables(parameter, caseScope.Scope, captured, isPatternPosition: true);

                    foreach (var issue in ValidateCapturesWithinSegments(methodCall, caseScope.Scope, path))
                        yield return issue;

                    caseScope.Scope = caseScope.Scope.With(captured);

                    foreach (var issue in ValidateArrayPatterns(methodCall, path))
                        yield return issue;

                    foreach (var issue in ValidateExpression(methodCall, EvaluationMode.PropertyName, caseScope.Scope, path))
                        yield return issue;
                    break;

                default:
                    foreach (var issue in ValidateExpression(expression, EvaluationMode.PropertyName, caseScope.Scope, path))
                        yield return issue;
                    break;
            }
        }

        // Mirrors ExpressionEvaluator and #is: as the whole pattern of #is (e.g. "#is(@value)"), or within an array or
        // object literal pattern, a bare variable that isn't already declared captures the matched value at that position
        // rather than being a reference to an existing variable.

        private static void CollectPatternVariables(Expression expression, ValidationScope scope, List<string> captured, bool isPatternPosition)
        {
            switch (expression)
            {
                case ArrayLiteralExpression array:
                    foreach (var element in array.Elements)
                        CollectPatternVariables(element, scope, captured, isPatternPosition: true);
                    break;

                case ObjectLiteralExpression obj:
                    foreach (var property in obj.Properties)
                        CollectPatternVariables(property.PropertyValue, scope, captured, isPatternPosition: true);
                    break;

                // A segment's variable (e.g. "@rest in ..") captures the run of elements that the segment matches.

                case ArrayPatternSegmentExpression segment:
                    CollectPatternVariables(segment.Element, scope, captured, isPatternPosition: true);
                    break;

                case RangeVariableExpression variable when isPatternPosition && variable.GetType() == typeof(RangeVariableExpression):
                    if (!scope.IsVariableDeclared(variable.Name) && !captured.Contains(variable.Name))
                        captured.Add(variable.Name);
                    break;
            }
        }

        private sealed class MatchCaseScope
        {
            public ValidationScope Scope { get; set; }

            public MatchCaseScope(ValidationScope scope)
            {
                Scope = scope;
            }
        }

        private IEnumerable<ValidationIssue> ValidateStatements(IJsonToken statements, string usingVariableName, ValidationScope scope)
        {
            if (statements.Type != JsonTokenType.Array)
            {
                yield return StatementIssue(new StatementViolation(ExceptionCode.UnableToPerformUsingLibraryCallOnNonArrayToken, default, statements.Type), statements.FullPath, UsingMethodName);
                yield break;
            }

            foreach (var statement in statements.AsArray())
            {
                var path = string.IsNullOrEmpty(statement.FullPath) ? statements.FullPath : statement.FullPath;
                var text = statement is IJsonValue value && value.ValueType == JsonValueType.String ? value.ToTypeOf<string>() : default;

                if (text is null || !_context.TokenReader.StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(text))
                {
                    var description = text ?? statement.ToString() ?? "null";

                    yield return StatementIssue(new StatementViolation(ExceptionCode.UnableToUseNonStatementExpressionWithinStatementBlock, default, description), path, description);
                    continue;
                }

                if (!TryReadAndParseExpression(path, text, EvaluationMode.PropertyValue, out var expression, out var issue))
                {
                    yield return issue!;
                    continue;
                }

                if (expression is null)
                {
                    continue;
                }

                foreach (var violation in StatementRules.GetViolationsFor(expression, usingVariableName, scope.IsVariableDeclared))
                    yield return StatementIssue(violation, path, text);

                foreach (var validationIssue in ValidateExpression(expression, EvaluationMode.PropertyValue, scope, path))
                    yield return validationIssue;
            }
        }

        private ValidationIssue StatementIssue(StatementViolation violation, string path, string symbol) =>
            new ValidationIssue(
                ValidationIssueType.InvalidMethodContext,
                violation.Code,
                _context.CreateExecutionErrorFor<JoltTransformerValidator<TContext>>(violation.Code, violation.Parameters).Message,
                path,
                symbol,
                false,
                violation.Span);

        private ValidationIssue StatementOutsideOfUsingBlockIssue(MethodCallExpression statement, string path, EvaluationMode mode) =>
            new ValidationIssue(
                ValidationIssueType.InvalidMethodContext,
                ExceptionCode.UnableToUseMethodOutsideOfStatementBlock,
                _context.CreateExecutionErrorFor<JoltTransformerValidator<TContext>>(ExceptionCode.UnableToUseMethodOutsideOfStatementBlock, statement.Signature.Alias).Message,
                path,
                statement.Signature.Alias,
                mode == EvaluationMode.PropertyName,
                statement.Span);

        private static ValidationScope BuildChildScope(MethodCallExpression methodCall, ValidationScope scope)
        {
            // Builds the child scope for a value-generator method call by extracting loop or alias variables
            // from its parameters.  Covers @x (and optionally @i) from #foreach and @x from #using.

            var names = new List<string>();

            foreach (var parameter in methodCall.ParameterValues)
            {
                switch (parameter)
                {
                    case EnumerateAsVariableExpression enumerate:
                        names.Add(enumerate.Variable.Name);
                        if (enumerate.Variable is RangeVariablePairExpression pair)
                            names.Add(pair.SecondVariable.Name);
                        break;

                    case VariableAliasExpression alias:
                        names.Add(alias.AliasVariable.Name);
                        break;
                }
            }

            return scope.With(names);
        }

        // Checks whether a property's name declares a sibling-visible variable and, if so, adds it to the
        // scope.  Two cases: a bare @varName declaration, or a value-generator method whose output is
        // assigned to a variable via "into @varName".

        private ValidationScope CollectSiblingScope(IJsonProperty property, ValidationScope scope)
        {
            var name = property.PropertyName;

            // Fast path: @varName declarations need no parsing — the name IS the variable.

            if (name.Length > 1 && name[0] == '@')
                return scope.With(name);

            if (!_context.TokenReader.StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(name))
                return scope;

            // Check for "into @varName" on a value-generator method (e.g., #foreach(...) into @temp).

            if (TryReadAndParseExpression(property.FullPath, name, EvaluationMode.PropertyName, out var expr, out _)
                && expr is MethodCallExpression methodCall
                && methodCall.GeneratedVariable != null)
            {
                return scope.With(methodCall.GeneratedVariable.Name);
            }

            return scope;
        }

        private bool IsExpressionIntroducingScopedVariables(Expression expression, ValidationScope scope, EvaluationMode mode) =>
            expression is MethodCallExpression methodCall && IsMethodCallExpressionIntroducingScopedVariables(methodCall, scope, mode)
            || expression is EnumerateAsVariableExpression
            || expression is LambdaMethodExpression
            || expression is RangeVariableExpression && mode == EvaluationMode.PropertyName;

        private bool IsMethodCallExpressionIntroducingScopedVariables(MethodCallExpression methodCall, ValidationScope scope, EvaluationMode mode)
        {
            if (methodCall.GeneratedVariable != null)
            {
                return true;
            }

            foreach(var parameter in methodCall.ParameterValues)
            {
                if (IsExpressionIntroducingScopedVariables(parameter, scope, mode))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryReadAndParseExpression(string expressionPath, string expressionString, EvaluationMode mode, out Expression? expression, out ValidationIssue? issue)
        {
            expression = default;
            issue = default;

            var expressionTokens = new TokenTracker(_context.TokenReader.ReadToEnd(expressionString, mode));

            try
            {
                if (_context.ExpressionParser.TryParseExpression(expressionTokens, _context, out expression))
                {
                    return true;
                }
            }
            catch(JoltException ex)
            {
                issue = new ValidationIssue(ValidationIssueType.SyntaxError, ex.Code, $"Error parsing expression at transformer path '{expressionPath}' with expression '{expressionString}': {ex.Message}", expressionPath, expressionString, mode == EvaluationMode.PropertyName, ex.Span ?? expressionTokens.GetFailureSpan(expressionString));
                return false;
            }
            catch(Exception)
            {
                // The parser may fail unexpectedly on incomplete or malformed input (e.g. while a transformer is being
                // edited). That is a problem with this expression, so it is reported rather than ending the validation.

                issue = new ValidationIssue(ValidationIssueType.SyntaxError, ExceptionCode.UnableToParseMalformedExpression, $"Error parsing expression at transformer path '{expressionPath}' with expression '{expressionString}': Unable to parse expression '{expressionString}', it may be incomplete or malformed", expressionPath, expressionString, mode == EvaluationMode.PropertyName, expressionTokens.GetFailureSpan(expressionString));
                return false;
            }

            return true;
        }

        private IEnumerable<ValidationIssue> ValidateValue(IJsonToken token, ValidationScope scope)
        {
            switch (token.Type)
            {
                case JsonTokenType.Object:
                    foreach (var issue in ValidateObject(token.AsObject(), scope))
                        yield return issue;
                    break;

                case JsonTokenType.Array:
                    foreach (var issue in ValidateArray(token.AsArray(), scope))
                        yield return issue;
                    break;

                case JsonTokenType.Value:
                {
                    var value = token.AsValue();

                    if (value.ValueType == JsonValueType.String)
                    {
                        var str = value.ToTypeOf<string>();

                        if (str != null && _context.TokenReader.StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(str))
                        {
                            if (!TryReadAndParseExpression(token.FullPath, str, EvaluationMode.PropertyValue, out var expr, out var issue))
                                yield return issue!;
                            else if (expr != null)
                            {
                                foreach (var statement in StatementRules.FindStatementsWithin(expr))
                                    yield return StatementOutsideOfUsingBlockIssue(statement, token.FullPath, EvaluationMode.PropertyValue);

                                foreach (var validationIssue in ValidateExpression(expr, EvaluationMode.PropertyValue, scope, token.FullPath))
                                    yield return validationIssue;
                            }
                        }
                    }

                    break;
                }
            }
        }

        private IEnumerable<ValidationIssue> ValidateArray(IJsonArray array, ValidationScope scope)
        {
            foreach (var element in array)
                foreach (var issue in ValidateValue(element, scope))
                    yield return issue;
        }

        private IEnumerable<ValidationIssue> ValidateExpression(Expression expression, EvaluationMode mode, ValidationScope scope, string path, bool isWithinArguments = false)
        {
            switch (expression)
            {
                case LiteralExpression _:
                case PathExpression _:
                case NullCoalescingExpression _:
                    break;

                // IndexOrSliceMethodResultExpression must precede MethodCallExpression since it extends it.

                case IndexOrSliceMethodResultExpression indexOrSlice:
                    foreach (var issue in ValidateMethodCall(indexOrSlice, mode, scope, path, isWithinArguments))
                        yield return issue;
                    foreach (var issue in ValidateExpression(indexOrSlice.ResultRange, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case MethodCallExpression methodCall:
                    foreach (var issue in ValidateMethodCall(methodCall, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case BinaryExpression binary:
                    foreach (var issue in ValidateExpression(binary.Left, mode, scope, path, isWithinArguments))
                        yield return issue;
                    foreach (var issue in ValidateExpression(binary.Right, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case LogicalNotExpression not:
                    foreach (var issue in ValidateExpression(not.Operand, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case ArrayLiteralExpression arrayLiteral:
                    foreach (var element in arrayLiteral.Elements)
                        foreach (var issue in ValidateExpression(element, mode, scope, path, isWithinArguments))
                            yield return issue;
                    break;

                case ObjectLiteralExpression objectLiteral:
                    foreach (var property in objectLiteral.Properties)
                        foreach (var issue in ValidateExpression(property.PropertyValue, mode, scope, path, isWithinArguments))
                            yield return issue;
                    break;

                case InterpolatedStringExpression interpolated:
                    foreach (var part in interpolated.Parts)
                        foreach (var issue in ValidateExpression(part, mode, scope, path, isWithinArguments))
                            yield return issue;
                    break;

                // SlicedVariableExpression and PropertyDereferenceExpression must precede RangeVariableExpression
                // since they both extend it.

                case Expression variableAccess when _patternVariablePropertiesOrIndexes.Contains(variableAccess) && ArrayPatternSegments.IsVariablePropertyOrIndex(variableAccess, out var accessedVariableName):
                    yield return new ValidationIssue(
                        ValidationIssueType.InvalidPattern,
                        ExceptionCode.UnableToMatchAgainstVariablePropertyOrIndexInPattern,
                        $"Unable to match against a property or index of the variable '{accessedVariableName}' in #is, since only a variable on its own can be part of a pattern, where it captures the value or stands for its declared value. Capture the value and test it with #given instead (e.g. '#is(@value) && #given(@value.total > 100)').",
                        path,
                        accessedVariableName,
                        mode == EvaluationMode.PropertyName,
                        variableAccess.Extent ?? variableAccess.Span);
                    break;

                case SlicedVariableExpression sliced:
                    if (!scope.IsVariableDeclared(sliced.Variable.Name))
                        yield return UndeclaredVariableIssue(sliced.Variable, path, mode);
                    foreach (var issue in ValidateExpression(sliced.Range, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case PropertyDereferenceExpression dereference:
                    if (!scope.IsVariableDeclared(dereference.Variable.Name))
                        yield return UndeclaredVariableIssue(dereference.Variable, path, mode);
                    foreach (var indexer in dereference.VariableIndexers.Concat(dereference.DereferenceChain.SelectMany(x => x.Indexers)))
                        foreach (var issue in ValidateExpression(indexer, mode, scope, path, isWithinArguments))
                            yield return issue;
                    break;

                // RangeVariablePairExpression also extends RangeVariableExpression; its .Name is the first variable.

                case RangeVariableExpression variable:
                    if (!scope.IsVariableDeclared(variable.Name))
                        yield return UndeclaredVariableIssue(variable, path, mode);
                    break;

                case EnumerateAsVariableExpression enumerate:

                    // The variable is being introduced here, not consumed — only validate the source.

                    foreach (var issue in ValidateExpression(enumerate.EnumerationSource, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case VariableAliasExpression alias:

                    // The alias variable is being introduced; only the source variable needs to be in scope.

                    if (!alias.IsSourceFromPath && alias.SourceVariable != null && !scope.IsVariableDeclared(alias.SourceVariable.Name))
                        yield return UndeclaredVariableIssue(alias.SourceVariable, path, mode);
                    break;

                case LambdaMethodExpression lambda:

                    // Lambda variables are scoped to the body only — create a child scope for them. A two-variable
                    // lambda (@acc;@current: ...) is a pair expression whose .Name is only the first variable.

                    var lambdaScope = lambda.Variable is RangeVariablePairExpression lambdaPair
                        ? scope.With(new[] { lambdaPair.Name, lambdaPair.SecondVariable.Name })
                        : scope.With(lambda.Variable.Name);
                    foreach (var issue in ValidateExpression(lambda.Body, mode, lambdaScope, path, isWithinArguments))
                        yield return issue;
                    break;

                case RangeExpression range:
                    foreach (var issue in ValidateExpression(range.StartIndex.Index, mode, scope, path, isWithinArguments))
                        yield return issue;

                    // A single index (e.g. "[@i]") is both ends of its range, so it's only checked once.

                    if (!range.IsSingleIndex)
                        foreach (var issue in ValidateExpression(range.EndIndex.Index, mode, scope, path, isWithinArguments))
                            yield return issue;
                    break;

                case RangeIndexExpression rangeIndex:
                    foreach (var issue in ValidateExpression(rangeIndex.Index, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;

                case RegexLiteralExpression regexLiteral:
                    if (!_patternRegexLiterals.Contains(regexLiteral))
                        yield return RegexLiteralOutsideOfPatternParameterIssue(regexLiteral, path, mode);
                    break;

                case ArrayPatternSegmentExpression segment:
                    if (!_patternSegments.Contains(segment))
                    {
                        yield return new ValidationIssue(
                            ValidationIssueType.InvalidPattern,
                            ExceptionCode.UnableToUseArrayPatternSegmentOutsideOfArrayPattern,
                            $"Unable to use the array pattern segment '{ArrayPatternSegments.Describe(segment)}' outside of an array pattern in #is, since it only describes elements to match.",
                            path,
                            ArrayPatternSegments.Describe(segment),
                            mode == EvaluationMode.PropertyName,
                            segment.Span);
                    }

                    foreach (var issue in ValidateExpression(segment.Element, mode, scope, path, isWithinArguments))
                        yield return issue;
                    foreach (var issue in ValidateExpression(segment.Range, mode, scope, path, isWithinArguments))
                        yield return issue;
                    break;
            }
        }

        /// <summary>
        /// Notes the segments of the array patterns in an #is call, and the regex literals within its patterns, as allowed
        /// where they are, and reports any segments whose bounds can never match an array, given the parts of the pattern
        /// around them (e.g. "[_, 2 in 3..5, 7]", where the 2s would start at index 1).
        /// </summary>
        private IEnumerable<ValidationIssue> ValidateArrayPatterns(MethodCallExpression isCall, string path)
        {
            // A regex literal within a pattern matches a string there, so it's allowed where it is. A property or index of
            // a variable isn't, which is reported where it's found, since a pattern can only have a variable on its own.

            foreach (var value in isCall.ParameterValues.Where(x => x != null).SelectMany(x => ArrayPatternSegments.FindPatternValues(x!)))
            {
                if (value is RegexLiteralExpression regex)
                    _patternRegexLiterals.Add(regex);
                else if (ArrayPatternSegments.IsVariablePropertyOrIndex(value, out _))
                    _patternVariablePropertiesOrIndexes.Add(value);
            }

            foreach (var pattern in isCall.ParameterValues.Where(x => x != null).SelectMany(x => ArrayPatternSegments.FindArrayPatterns(x!)))
            {
                foreach (var segment in pattern.Elements.OfType<ArrayPatternSegmentExpression>())
                    _patternSegments.Add(segment);

                foreach (var (segment, reason) in ArrayPatternSegments.FindBoundsThatNeverMatch(pattern))
                {
                    var description = ArrayPatternSegments.Describe(segment);

                    yield return new ValidationIssue(
                        ValidationIssueType.InvalidPattern,
                        ExceptionCode.ArrayPatternSegmentBoundsCanNeverMatch,
                        $"The array pattern segment '{description}' can never match an array, since {reason}.",
                        path,
                        description,
                        true,
                        segment.Span);
                }
            }
        }

        /// <summary>
        /// Reports the variables in an #is pattern that would be captured once for each element of an array pattern segment,
        /// keeping only the last element's value: those within an object or array that's the element of a segment that can
        /// match more than one element (e.g. the "@name" of "[{ 'name': @name } in ..]"), at any depth. A variable that's
        /// the segment's own element captures the whole run instead, and a segment that can be shown to match exactly one
        /// element (e.g. "{ 'name': @name } in 1..2") captures its variables once.
        /// </summary>
        private static IEnumerable<ValidationIssue> ValidateCapturesWithinSegments(MethodCallExpression isCall, ValidationScope scope, string path)
        {
            foreach (var parameter in isCall.ParameterValues.Where(x => x is ArrayLiteralExpression || x is ObjectLiteralExpression))
            {
                foreach (var (variable, segment) in FindCapturesRepeatedBySegments(parameter!, scope, repeatingSegment: null))
                {
                    var description = ArrayPatternSegments.Describe(segment);

                    yield return new ValidationIssue(
                        ValidationIssueType.InvalidPattern,
                        ExceptionCode.VariableCapturedForEachElementOfArrayPatternSegment,
                        $"The variable '{variable.Name}' would be captured once for each element that the array pattern segment '{description}' matches, so only the last element's value would be kept, since the segment can match more than one element.",
                        path,
                        variable.Name,
                        true,
                        variable.Span);
                }
            }
        }

        // Mirrors CollectPatternVariables in what counts as a capture, with the nearest segment around it that can match
        // more than one element, if any.

        private static IEnumerable<(RangeVariableExpression Variable, ArrayPatternSegmentExpression Segment)> FindCapturesRepeatedBySegments(Expression pattern, ValidationScope scope, ArrayPatternSegmentExpression? repeatingSegment)
        {
            switch (pattern)
            {
                case ArrayLiteralExpression array:
                    var segmentsOfOneElement = ArrayPatternSegments.FindSegmentsOfOneElement(array);

                    foreach (var element in array.Elements)
                    {
                        if (element is ArrayPatternSegmentExpression segment)
                        {
                            // A variable as the segment's element captures the run once, so only a segment around this one
                            // repeats it.

                            var repeating = segment.Element is RangeVariableExpression || segmentsOfOneElement.Contains(segment) ? repeatingSegment : segment;

                            foreach (var found in FindCapturesRepeatedBySegments(segment.Element, scope, repeating))
                                yield return found;
                        }
                        else
                        {
                            foreach (var found in FindCapturesRepeatedBySegments(element, scope, repeatingSegment))
                                yield return found;
                        }
                    }
                    break;

                case ObjectLiteralExpression obj:
                    foreach (var property in obj.Properties)
                        foreach (var found in FindCapturesRepeatedBySegments(property.PropertyValue, scope, repeatingSegment))
                            yield return found;
                    break;

                case RangeVariableExpression variable when repeatingSegment != null && variable.GetType() == typeof(RangeVariableExpression) && !scope.IsVariableDeclared(variable.Name):
                    yield return (variable, repeatingSegment);
                    break;
            }
        }

        private IEnumerable<ValidationIssue> ValidateMethodCall(MethodCallExpression methodCall, EvaluationMode mode, ValidationScope scope, string path, bool isWithinArguments = false)
        {
            var signature = methodCall.Signature;

            // Mirrors ExpressionEvaluator: the arguments of a method call in a property name are evaluated as property
            // values, so a method call within them must be valid in a property value rather than a property name. The
            // mode itself is still passed along unchanged so issues are reported as being in the property name.

            var contextMode = isWithinArguments ? EvaluationMode.PropertyValue : mode;

            if (contextMode == EvaluationMode.PropertyName && !signature.IsAllowedAsPropertyName)
            {
                yield return new ValidationIssue(
                    ValidationIssueType.InvalidMethodContext,
                    ExceptionCode.UnableToUseMethodWithinPropertyName,
                    $"Method '{signature.Alias}' is not valid in a property name context.",
                    path,
                    signature.Alias,
                    mode == EvaluationMode.PropertyName,
                    methodCall.Span);
            }

            // Statement methods are exempt from the property-value check because where they
            // may appear is decided by StatementRules, which has its own issues to report.

            if (contextMode == EvaluationMode.PropertyValue && !signature.IsAllowedAsPropertyValue && !signature.IsAllowedAsStatement)
            {
                yield return new ValidationIssue(
                    ValidationIssueType.InvalidMethodContext,
                    ExceptionCode.UnableToUseMethodWithinPropertyValue,
                    $"Method '{signature.Alias}' is not valid in a property value context.",
                    path,
                    signature.Alias,
                    mode == EvaluationMode.PropertyName,
                    methodCall.Span);
            }

            if (signature.IsUnsafe)
            {
                yield return new ValidationIssue(
                    ValidationIssueType.UnsafeMethodUsage,
                    ExceptionCode.UnsafeMethodCallNotAllowed,
                    $"Method '{signature.Alias}' is unsafe. Enable unsafe evaluations via JoltOptions.WithUnsafeAllowed() if this is intentional.",
                    path,
                    signature.Alias,
                    mode == EvaluationMode.PropertyName,
                    methodCall.Span);
            }

            // A #transformWith call must name a registered transformer. Only literal names can be checked statically,
            // since a name from a path or variable is not known until the transformer runs.

            if (signature.IsSystemMethod
                && signature.Alias == TransformWithMethodName
                && methodCall.ParameterValues.Length > 1
                && methodCall.ParameterValues[1] is LiteralExpression transformerName
                && transformerName.Type == typeof(string)
                && !_context.TransformerRegistrations.Any(x => x.TransformerName == transformerName.Value))
            {
                yield return new ValidationIssue(
                    ValidationIssueType.MissingTransformerReference,
                    ExceptionCode.UnableToLocateReferencedTransformer,
                    $"Transformer '{transformerName.Value}' is not registered, so it cannot be used with #{TransformWithMethodName}().",
                    path,
                    transformerName.Value,
                    mode == EvaluationMode.PropertyName,
                    transformerName.Span);
            }

            // Arity check: mirrors the parameter-counting logic in ExpressionEvaluator.
            // System methods append an EvaluationContext as the final formal parameter; exclude it from
            // the user-visible count. The last user parameter may be variadic (0 or more) or optional.

            var formalCount = signature.Parameters.Length;
            var hasEvaluationContext = formalCount > 0 && signature.Parameters[^1].Type == typeof(EvaluationContext);
            var userParamCount = hasEvaluationContext ? formalCount - 1 : formalCount;
            var actualCount = methodCall.ParameterValues.Length;

            if (userParamCount == 0)
            {
                if (actualCount > 0)
                {
                    yield return new ValidationIssue(
                        ValidationIssueType.ArgumentCountMismatch,
                        ExceptionCode.MethodCallActualParameterCountExceedsFormalParameterCount,
                        $"Method '{signature.Alias}' expects no arguments but received {actualCount}.",
                        path,
                        signature.Alias,
                        mode == EvaluationMode.PropertyName,
                        methodCall.Span);
                }
            }
            else
            {
                var lastUserParam = signature.Parameters[userParamCount - 1];
                var lastIsVariadic = lastUserParam.IsVariadic;
                var lastIsOptional = lastUserParam.IsOptional;

                var minArgs = (lastIsVariadic || lastIsOptional) ? userParamCount - 1 : userParamCount;
                var maxArgs = lastIsVariadic ? int.MaxValue : userParamCount;

                if (actualCount < minArgs)
                {
                    yield return new ValidationIssue(
                        ValidationIssueType.ArgumentCountMismatch,
                        ExceptionCode.MissingRequiredMethodParameter,
                        $"Method '{signature.Alias}' expects {(minArgs == maxArgs ? $"{minArgs}" : $"{minArgs}–{(lastIsVariadic ? "∞" : maxArgs.ToString())}")} argument(s) but received {actualCount}.",
                        path,
                        signature.Alias,
                        mode == EvaluationMode.PropertyName,
                        methodCall.Span);
                }

                if (!lastIsVariadic && actualCount > maxArgs)
                {
                    yield return new ValidationIssue(
                        ValidationIssueType.ArgumentCountMismatch,
                        ExceptionCode.MethodCallActualParameterCountExceedsFormalParameterCount,
                        $"Method '{signature.Alias}' expects {(minArgs == maxArgs ? $"{minArgs}" : $"{minArgs}–{(lastIsVariadic ? "∞" : maxArgs.ToString())}")} argument(s) but received {actualCount}.",
                        path,
                        signature.Alias,
                        mode == EvaluationMode.PropertyName,
                        methodCall.Span);
                }
            }

            for (var i = 0; i < methodCall.ParameterValues.Length; i++)
            {
                var parameter = methodCall.ParameterValues[i];

                // A regex literal is only checked here, where it's known which parameter it's given to. Anywhere else,
                // ValidateExpression reports it.

                if (parameter is RegexLiteralExpression regexLiteral)
                {
                    if (userParamCount > 0 && i < userParamCount && signature.Parameters[i].AcceptsRegex
                        || userParamCount > 0 && i >= userParamCount && signature.Parameters[userParamCount - 1].IsVariadic && signature.Parameters[userParamCount - 1].AcceptsRegex)
                    {
                        continue;
                    }

                    yield return RegexLiteralOutsideOfPatternParameterIssue(regexLiteral, path, mode);

                    continue;
                }

                foreach (var issue in ValidateExpression(parameter, mode, scope, path, isWithinArguments: true))
                {
                    yield return issue;
                }
            }
        }

        private static ValidationIssue RegexLiteralOutsideOfPatternParameterIssue(RegexLiteralExpression regexLiteral, string path, EvaluationMode mode) =>
            new ValidationIssue(
                ValidationIssueType.InvalidArgument,
                ExceptionCode.UnableToUseRegexLiteralOutsideOfPatternParameter,
                $"Unable to use the regex literal '{regexLiteral.Text}' here, since a regex literal can only be the argument for a parameter that takes a pattern, such as the pattern of #isRegexMatch or #regexReplace, or be part of a pattern in #is.",
                path,
                regexLiteral.Text,
                mode == EvaluationMode.PropertyName,
                regexLiteral.Span);

        private static ValidationIssue UndeclaredVariableIssue(RangeVariableExpression variable, string path, EvaluationMode mode) =>
            new ValidationIssue(
                ValidationIssueType.UndeclaredVariable,
                ExceptionCode.AttemptedToUseUndeclaredVariable,
                $"Range variable '{variable.Name}' is referenced but has not been declared in the current scope.",
                path,
                variable.Name,
                mode == EvaluationMode.PropertyName,
                variable.Span);

        /// <summary>
        /// Tracks the tokens of an expression as the parser reads them, so that a parsing failure can be located: the
        /// parser reads one token ahead, so the most recent token is the one it was looking at when it failed.
        /// </summary>
        private sealed class TokenTracker : IEnumerable<ExpressionToken>
        {
            private readonly IEnumerable<ExpressionToken> _tokens;
            private ExpressionToken? _current;
            private bool _isEnded;
            private bool _isFaulted;

            public TokenTracker(IEnumerable<ExpressionToken> tokens)
            {
                _tokens = tokens;
            }

            /// <summary>
            /// Gets where parsing failed: at the token being looked at, at the end of the expression when the parser
            /// expected more, or just past the last token when the expression could not be split into tokens there.
            /// </summary>
            public ExpressionSpan? GetFailureSpan(string expression)
            {
                var afterCurrent = _current?.Span?.End ?? 0;

                if (_isFaulted)
                {
                    while (afterCurrent < expression.Length && char.IsWhiteSpace(expression[afterCurrent]))
                    {
                        afterCurrent++;
                    }

                    return new ExpressionSpan(afterCurrent, afterCurrent < expression.Length ? 1 : 0);
                }

                return _isEnded ? new ExpressionSpan(afterCurrent, 0) : _current?.Span;
            }

            public IEnumerator<ExpressionToken> GetEnumerator()
            {
                _current = null;
                _isEnded = false;
                _isFaulted = false;

                using var tokens = _tokens.GetEnumerator();

                while (true)
                {
                    bool hasNext;

                    try
                    {
                        hasNext = tokens.MoveNext();
                    }
                    catch
                    {
                        // The expression could not be split into tokens past the current one.
                        _isFaulted = true;
                        throw;
                    }

                    if (!hasNext)
                    {
                        _isEnded = true;
                        yield break;
                    }

                    _current = tokens.Current;

                    yield return _current;
                }
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
