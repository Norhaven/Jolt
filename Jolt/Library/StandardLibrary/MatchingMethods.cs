using Jolt.Evaluation;
using Jolt.Evaluation.Matching;
using Jolt.Exceptions;
using Jolt.Expressions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal sealed class MatchingMethods
    {
        [JoltLibraryMethod("match", isValueGenerator: true)]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName)]
        [return: JoltSupportedTypes(JoltTypes.AnyOrNull)]
        public static IJsonToken? Match([JoltSupportedTypes(JoltTypes.AnyOrNull)] VariableAlias sourceAlias, EvaluationContext context)
        {
            var token = context.Token.CurrentTransformerToken;

            if (!token.Type.IsAnyOf(JsonTokenType.Array))
            {
                return null;
            }

            var closestViableSourceToken = sourceAlias.Source switch
            {
                QueryPathReference path => context.SelectTokenAt(path),
                RangeVariable rangeVariable => rangeVariable.Value,
                _ => throw context.CreateExecutionErrorFor<MatchingMethods>(ExceptionCode.UnableToPerformUsingLibraryCallDueToInvalidParameter, sourceAlias.Source)
            };

            // A missing path has no value, so it's matched as null: by "#is(null)", if there's one, or else by "#default()".

            var matchVariable = new RangeVariable(sourceAlias.Variable.Name, closestViableSourceToken?.Copy()!);

            context.Scope.AddOrUpdateVariable(matchVariable);

            try
            {
                var caseIndex = 0;

                foreach (var caseBlock in token.AsArray())
                {
                    var caseOrigin = context.Token.Origin?.Element(caseIndex++);

                    // We're introducing a new variables layer dedicated to any variables that show up within
                    // the evaluation of a given case block. We don't want them to bleed over into other cases,
                    // so we're not putting these in the match variable scope.

                    context.Scope.AddEmptyVariablesLayer();

                    try
                    {
                        if (caseBlock.Type != JsonTokenType.Object)
                        {
                            throw context.CreateExecutionErrorFor<MatchingMethods>(ExceptionCode.MatchCaseBlockMustBeAnObject);
                        }

                        // Only the first property is the case. Any after it are ignored, which validation reports.

                        var caseProperty = caseBlock.AsObject().FirstOrDefault();

                        if (caseProperty is null)
                        {
                            throw context.CreateExecutionErrorFor<MatchingMethods>(ExceptionCode.MatchCaseBlockMustBeAnObjectWithExactlyOneProperty);
                        }

                        var propertyNameToken = new EvaluationToken(
                            caseProperty.PropertyName,
                            default,
                            token,
                            default,
                            default,
                            parentRangeVariable: matchVariable,
                            isWithinMatchBlock: true).WithOrigin(caseOrigin?.Property(caseProperty.PropertyName));

                        var result = context.Transform(propertyNameToken, context.Scope);

                        if (result.Type != JsonTokenType.Value || result.AsValue().ValueType != JsonValueType.Boolean)
                        {
                            throw context.CreateExecutionErrorFor<MatchingMethods>(ExceptionCode.UnableToEvaluateResultOfMatchCaseExpressionDueToNonBooleanResult);
                        }

                        var isMatch = result.AsValue().ToTypeOf<bool>();

                        if (isMatch)
                        {
                            var valueExpression = caseProperty.Value.ToTypeOf<string>();
                            var actualTokens = context.JsonContext.TokenReader.ReadToEnd(valueExpression, EvaluationMode.PropertyValue);

                            if (!context.JsonContext.ExpressionParser.TryParseExpression(actualTokens, context.JsonContext, out var expression))
                            {
                                throw context.CreateExecutionErrorFor<MatchingMethods>(ExceptionCode.UnableToParseMatchCaseBlockValueExpression, valueExpression);
                            }

                            var propertyValueToken = new EvaluationToken(
                                context.Token.PropertyName,
                                context.Token.ResolvedPropertyName,
                                default,
                                caseProperty.Value).WithOrigin(caseOrigin?.Property(caseProperty.PropertyName));

                            var evaluationContext = new EvaluationContext(
                                EvaluationMode.PropertyValue,
                                expression,
                                context.JsonContext,
                                propertyValueToken,
                                context.Scope,
                                context.Transform);

                            // The case's value is another JSON string than the one that calls #match.

                            var observations = (context.JsonContext.ExpressionEvaluator as ExpressionEvaluator)?.Observations;

                            using var evaluating = observations?.EvaluatingString(propertyValueToken.Origin, isPropertyName: false);

                            var caseResult = observations is null
                                ? context.JsonContext.ExpressionEvaluator.Evaluate(evaluationContext)
                                : observations.ObserveExpression(() => context.JsonContext.ExpressionEvaluator.Evaluate(evaluationContext));

                            return caseResult.TransformedToken;
                        }
                    }
                    finally
                    {
                        context.Scope.RemoveCurrentVariablesLayer();
                    }
                }

                return context.CreateTokenFrom(null);
            }
            finally
            {
                context.Scope.RemoveCurrentVariablesLayer();
            }
        }

        [JoltLibraryMethod("is", isValueGenerator: true)]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.MatchBlock)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? IsType([JoltSupportedTypes(JoltTypes.AnyType | JoltTypes.Array | JoltTypes.Object | JoltTypes.String | JoltTypes.Number | JoltTypes.Boolean | JoltTypes.Regex)] object typeToCheckAgainst, EvaluationContext context)
        {
            var implicitMatchValue = context.Token.ParentRangeVariable?.Value;
            var isMatched = false;

            // A variable that isn't declared yet captures the value, whatever it is, so that a case can test it further
            // (e.g. "#is(@order) && #given(@order.total > 100)") or use it as a last case. A declared variable stands for
            // its value, which is matched as that value would be if it were written here, as it is within a pattern.

            if (typeToCheckAgainst is RangeVariable variable)
            {
                if (!context.Scope.ContainsVariable(variable.Name))
                {
                    CommitCapturesIfMatched(true, new Dictionary<string, IJsonToken?>(StringComparer.Ordinal) { [variable.Name] = implicitMatchValue }, context);

                    return context.CreateTokenFrom(true);
                }

                typeToCheckAgainst = variable.Value!;
            }

            // "null" is read as the null literal rather than as a type keyword, as it's both, so it's the null type here.

            if (typeToCheckAgainst is null || (typeToCheckAgainst is IJsonToken nullToken && ValueResolutionExtensions.IsNull(nullToken)))
            {
                typeToCheckAgainst = MatchCaseType.Null;
            }
            
            if (typeToCheckAgainst is MatchCaseType type)
            {
                isMatched = type switch
                {
                    MatchCaseType.Array => implicitMatchValue?.Type == JsonTokenType.Array,
                    MatchCaseType.Object => implicitMatchValue?.Type == JsonTokenType.Object,
                    MatchCaseType.Null => implicitMatchValue?.Type == JsonTokenType.Null || implicitMatchValue == null,
                    _ => false
                };

                if (!isMatched && implicitMatchValue?.Type == JsonTokenType.Value)
                {
                    var valueType = implicitMatchValue.AsValue().ValueType;

                    isMatched = type switch
                    {
                        MatchCaseType.Boolean => valueType == JsonValueType.Boolean,
                        MatchCaseType.Decimal => valueType == JsonValueType.Number && implicitMatchValue.ToTypeOf<string>().Contains('.'),
                        MatchCaseType.Integer => valueType == JsonValueType.Number && !implicitMatchValue.ToTypeOf<string>().Contains('.'),
                        MatchCaseType.String => valueType == JsonValueType.String,
                        _ => false
                    };
                }
            }
            else if (typeToCheckAgainst is IJsonObject patternObject && implicitMatchValue is IJsonObject matchObject)
            {
                var captures = new Dictionary<string, IJsonToken?>(StringComparer.Ordinal);

                isMatched = !patternObject.Any() || IsObjectPatternMatch(patternObject, matchObject, captures, context);

                CommitCapturesIfMatched(isMatched, captures, context);
            }
            else if (typeToCheckAgainst is IJsonArray patternArray && implicitMatchValue is IJsonArray matchArray)
            {
                var captures = new Dictionary<string, IJsonToken?>(StringComparer.Ordinal);

                isMatched = IsArrayPatternMatch(patternArray, matchArray, captures, context);

                CommitCapturesIfMatched(isMatched, captures, context);
            }
            else if (typeToCheckAgainst is Regex regex)
            {
                // A regex literal matches a string that it finds a match in. Any other value never matches, and isn't
                // converted to text first, so a number to match as text is converted before it's matched on (e.g. by
                // declaring a variable with #toString and matching on that).

                isMatched = RegexPattern.From(regex, context).IsMatchForString(implicitMatchValue, context);
            }
            else if (IsScalarLiteral(typeToCheckAgainst))
            {
                // A string, number or boolean matches a value that's equal to it, as it does within an array or object
                // pattern, so numbers are compared by value (e.g. 1 matches 1.0) and a value of another type never matches.

                isMatched = implicitMatchValue?.Type == JsonTokenType.Value &&
                    JsonContentComparer.Instance.Equals(context.CreateTokenFrom(typeToCheckAgainst), implicitMatchValue);
            }
            else
            {
                isMatched = false;
            }

            return context.CreateTokenFrom(isMatched);
        }

        /// <summary>
        /// Sets the variables that a pattern captured, once the whole pattern has matched, so that a part of it that
        /// matched before another part failed (or before an array pattern tried another way of matching) sets none.
        /// </summary>
        /// <summary>
        /// Gets whether an argument of #is is a string, number or boolean literal, rather than a type or a pattern. The
        /// null literal is the null type, so it's matched as that.
        /// </summary>
        private static bool IsScalarLiteral(object? value)
        {
            switch (value)
            {
                case string _:
                case bool _:
                    return true;
                case IJsonValue jsonValue:
                    return jsonValue.ValueType == JsonValueType.String || jsonValue.ValueType == JsonValueType.Number || jsonValue.ValueType == JsonValueType.Boolean;
                case IConvertible convertible:
                    var typeCode = convertible.GetTypeCode();
                    return typeCode >= TypeCode.SByte && typeCode <= TypeCode.Decimal;
                default:
                    return false;
            }
        }

        private static void CommitCapturesIfMatched(bool isMatched, Dictionary<string, IJsonToken?> captures, EvaluationContext context)
        {
            if (!isMatched)
            {
                return;
            }

            foreach (var capture in captures)
            {
                context.Scope.AddOrUpdateVariable(new RangeVariable(capture.Key, capture.Value), forceApplyToCurrentLayer: true);
            }
        }

        /// <summary>
        /// Matches an array with an array pattern, whose elements are matched in order, so the pattern must account for
        /// every element of the array. Each element of the pattern is one of:
        /// <list type="bullet">
        /// <item>a value, which matches one element that's equal to it (see <see cref="JsonContentComparer"/>);</item>
        /// <item>an object or array, which is itself a pattern that matches one element (e.g. "[{ 'a': _ }]" matches an
        /// array of one object that has an "a" property);</item>
        /// <item>a discard ("_"), which matches any one element;</item>
        /// <item>a variable that isn't declared yet, which matches any one element and captures it;</item>
        /// <item>a segment (e.g. "2 in ..^3"), which matches a run of one or more elements that each match its element.
        /// Its range gives the run's bounds as indexes into the array (end exclusive, with "^" counting from the end),
        /// where a start that's left out is where the previous part of the pattern ended, and an end that's left out is
        /// as far as the rest of the pattern allows. A variable as its element captures the run as a new array.</item>
        /// </list>
        /// A segment with an open end could end at several places, so each is tried in turn until the rest of the pattern
        /// matches what follows it (e.g. "[_ in .., 3, _ in ..]" matches any array with a 3 that isn't at either end).
        /// </summary>
        private static bool IsArrayPatternMatch(IJsonArray? patternArray, IJsonArray? matchArray, Dictionary<string, IJsonToken?> captures, EvaluationContext context)
        {
            if (patternArray is null || matchArray is null)
            {
                return false;
            }

            var items = patternArray.ToArray();
            var markers = items.Select(PatternMarkers.Read).ToArray();
            var elements = matchArray.ToArray();

            // Every part of a pattern matches at least one element, so the parts after any one need at least as many
            // elements as there are of them.

            int MinimumWidthFrom(int itemIndex) => items.Length - itemIndex;

            bool MatchFrom(int itemIndex, int position)
            {
                if (itemIndex == items.Length)
                {
                    return position == elements.Length;
                }

                var marker = markers[itemIndex];

                if (marker?.Kind != PatternMarkerKind.Segment)
                {
                    if (position >= elements.Length)
                    {
                        return false;
                    }

                    var beforeElement = Snapshot(captures);

                    if (TryMatchElement(items[itemIndex], marker, elements[position], captures, context) && MatchFrom(itemIndex + 1, position + 1))
                    {
                        return true;
                    }

                    Restore(captures, beforeElement);

                    return false;
                }

                // A segment's explicit start must be where the previous part of the pattern ended.

                if (marker.Start.ResolveFor(elements.Length) is long start && start != position)
                {
                    return false;
                }

                var elementMarker = PatternMarkers.Read(marker.Element);
                var isCapture = elementMarker?.Kind == PatternMarkerKind.Capture;
                var latestEnd = elements.Length - MinimumWidthFrom(itemIndex + 1);
                var explicitEnd = marker.End.ResolveFor(elements.Length);
                var firstEnd = explicitEnd ?? position + 1;
                var lastEnd = explicitEnd ?? latestEnd;

                if (firstEnd <= position || lastEnd > latestEnd)
                {
                    return false;
                }

                // Each longer run has the shorter one's elements, so the runs are tried shortest first, and once an
                // element doesn't match, no longer run can. A variable as the segment's element captures the whole run
                // rather than each element.

                var beforeSegment = Snapshot(captures);

                for (var end = position + 1; end <= lastEnd; end++)
                {
                    if (!isCapture && !TryMatchElement(marker.Element, elementMarker, elements[end - 1], captures, context))
                    {
                        break;
                    }

                    if (end < firstEnd)
                    {
                        continue;
                    }

                    var beforeRest = Snapshot(captures);

                    if (isCapture)
                    {
                        captures[elementMarker!.VariableName!] = context.CreateArrayFrom(elements.Skip(position).Take(end - position).ToArray());
                    }

                    if (MatchFrom(itemIndex + 1, end))
                    {
                        return true;
                    }

                    Restore(captures, beforeRest);
                }

                Restore(captures, beforeSegment);

                return false;
            }

            return MatchFrom(0, 0);
        }

        /// <summary>
        /// Matches one element with a part of a pattern that matches one element: a discard, which matches any element, a
        /// capture, which matches any element and captures it, an object or array, which is matched as a pattern of its own
        /// (so an object pattern needs only the properties it lists), or a value that the element must be equal to. What a
        /// failed match captured along the way is left for the caller to put back.
        /// </summary>
        private static bool TryMatchElement(IJsonToken? pattern, PatternMarker? marker, IJsonToken? element, Dictionary<string, IJsonToken?> captures, EvaluationContext context)
        {
            switch (marker?.Kind)
            {
                case PatternMarkerKind.Discard:
                    return true;

                case PatternMarkerKind.Capture:
                    captures[marker.VariableName!] = element;
                    return true;

                case PatternMarkerKind.Segment:
                    return false;

                case PatternMarkerKind.Regex:
                    return IsRegexMarkerMatch(marker, element, context);
            }

            return pattern?.Type switch
            {
                JsonTokenType.Object => element?.Type == JsonTokenType.Object && IsObjectPatternMatch(pattern.AsObject(), element.AsObject(), captures, context),
                JsonTokenType.Array => element?.Type == JsonTokenType.Array && IsArrayPatternMatch(pattern.AsArray(), element.AsArray(), captures, context),
                _ => JsonContentComparer.Instance.Equals(pattern, element)
            };
        }

        /// <summary>
        /// Matches a value with a regex literal within an array or object pattern, which only matches a string, as a regex
        /// literal does as the whole pattern.
        /// </summary>
        private static bool IsRegexMarkerMatch(PatternMarker marker, IJsonToken? value, EvaluationContext context)
        {
            return RegexPattern.From(marker.Pattern!, marker.Options, context).IsMatchForString(value, context);
        }

        private static Dictionary<string, IJsonToken?> Snapshot(Dictionary<string, IJsonToken?> captures)
        {
            return new Dictionary<string, IJsonToken?>(captures, StringComparer.Ordinal);
        }

        /// <summary>
        /// Puts the captured variables back as they were before a part of the pattern that didn't match was tried.
        /// </summary>
        private static void Restore(Dictionary<string, IJsonToken?> captures, Dictionary<string, IJsonToken?> snapshot)
        {
            captures.Clear();

            foreach (var capture in snapshot)
            {
                captures[capture.Key] = capture.Value;
            }
        }

        private static bool IsPropertyValueSameType(IJsonToken? patternToken, IJsonToken? matchToken)
        {
            if (patternToken is null && matchToken is null)
            {
                return true;
            }

            if (patternToken is null || matchToken is null)
            {
                return false;
            }

            if (patternToken.Type != matchToken.Type)
            {
                return false;
            }

            if (patternToken.Type == JsonTokenType.Value)
            {
                return patternToken.AsValue().ValueType == matchToken.AsValue().ValueType;
            }

            return true;
        }

        /// <summary>
        /// Compares a property's value with the pattern's, as #contains and the set methods compare values: numbers by value
        /// (so 1 matches 1.0, and 2 doesn't match 2.5), strings with their case, and values of different types never.
        /// </summary>
        private static bool IsPropertyValueMatch(IJsonValue patternValue, IJsonValue matchValue)
        {
            return JsonContentComparer.Instance.Equals(patternValue, matchValue);
        }

        /// <summary>
        /// Matches an object with an object pattern, which requires the properties it lists (the object may have others).
        /// A property's value in the pattern is matched as an element of an array pattern is, and one that's itself an
        /// object or array pattern is matched as one.
        /// </summary>
        private static bool IsObjectPatternMatch(IJsonObject patternObject, IJsonObject matchObject, Dictionary<string, IJsonToken?> captures, EvaluationContext context)
        {
            foreach (var property in patternObject)
            {
                if (!matchObject.HasProperty(property.PropertyName))
                {
                    return false;
                }

                var matchValue = matchObject[property.PropertyName];
                var marker = PatternMarkers.Read(property.Value);

                switch (marker?.Kind)
                {
                    case PatternMarkerKind.Capture:
                        captures[marker.VariableName!] = matchValue;
                        continue;

                    case PatternMarkerKind.Discard:
                        continue;

                    case PatternMarkerKind.Segment:
                        return false;

                    case PatternMarkerKind.Regex when IsRegexMarkerMatch(marker, matchValue, context):
                        continue;

                    case PatternMarkerKind.Regex:
                        return false;
                }

                if (!IsPropertyValueSameType(property.Value, matchValue))
                {
                    return false;
                }

                var isPropertyValueMatched = property.Value?.Type switch
                {
                    JsonTokenType.Object => IsObjectPatternMatch(property.Value.AsObject(), matchValue!.AsObject(), captures, context),
                    JsonTokenType.Array => IsArrayPatternMatch(property.Value.AsArray(), matchValue!.AsArray(), captures, context),
                    JsonTokenType.Null when matchValue.IsValue() && matchValue!.AsValue().ValueType == JsonValueType.Null => true,
                    JsonTokenType.Value when matchValue.IsValue() => IsPropertyValueMatch(property.Value.AsValue(), matchValue!.AsValue()),
                    _ => false
                };

                if (!isPropertyValueMatched)
                {
                    return false;
                }
            }

            return true;
        }

        [JoltLibraryMethod("default", isValueGenerator: true)]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.MatchBlock)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? Default(EvaluationContext context)
        {
            return context.CreateTokenFrom(true);
        }

        [JoltLibraryMethod("given", isValueGenerator: true)]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.MatchBlock)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? Given([JoltSupportedTypes(JoltTypes.Boolean)] [LazyEvaluation] Expression expression, EvaluationContext context)
        {
            // The 'given' method is a special case within pattern matching. It has to appear on the property name side
            // of the match case but it also needs to allow regular methods and operations that would ultimately
            // return a boolean value. To allow this, we're pretending we're on the property value side for the
            // purposes of this expression evaluation.

            var evaluationContext = new EvaluationContext(
                EvaluationMode.PropertyValue,
                expression,
                context.JsonContext,
                context.Token,
                context.Scope,
                context.Transform
            );

            var result = context.JsonContext.ExpressionEvaluator.Evaluate(evaluationContext);

            if (result.TransformedToken.Type != JsonTokenType.Value || result.TransformedToken.AsValue().ValueType != JsonValueType.Boolean)
            {
                throw context.CreateExecutionErrorFor<MatchingMethods>(ExceptionCode.UnableToEvaluateResultOfGivenExpressionDueToNonBooleanResult);
            }

            return result.TransformedToken;
        }
    }
}
