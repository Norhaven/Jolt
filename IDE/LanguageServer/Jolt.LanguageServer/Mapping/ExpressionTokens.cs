using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.LanguageServer.Protocol;
using Jolt.Parsing;
using System;
using System.Collections.Generic;

namespace Jolt.LanguageServer.Mapping
{
    /// <summary>
    /// Reads the Jolt expression in a transformer's JSON string with the Jolt library's own tokenizer, so that the
    /// client's refactorings read expressions exactly as the Jolt library in use does, whichever version it is. The
    /// tokens' spans are mapped to document offsets, and adjusted where Jolt's spans leave out the operator written
    /// before a token (a pipe, or a property dereference's dot).
    /// </summary>
    internal static class ExpressionTokens
    {
        private const string Arrow = "->";
        private const string RangeOperator = "..";

        /// <summary>
        /// Reads the expression in the JSON string at the given document offset, or returns null when the text isn't
        /// valid JSON or the offset isn't within a string's text.
        /// </summary>
        public static ExpressionTokensResult? Read(string text, int offset)
        {
            JsonSyntaxNode root;

            try
            {
                root = JsonSyntaxParser.Parse(text);
            }
            catch (JsonSyntaxException)
            {
                return null;
            }

            var found = FindString(root, offset, isPropertyName: false);

            if (found is null)
            {
                return null;
            }

            var (node, isPropertyName) = found.Value;
            var reader = new TokenReader(new MessageProvider(JoltOptions.Default));
            var result = new ExpressionTokensResult
            {
                Start = node.Start + 1,
                End = node.End - 1,
                IsPropertyName = isPropertyName,
                IsExpression = reader.StartsWithMethodCallOrOpenParenthesesOrRangeVariableOrOpenSquareBracketOrOpenCurlyBraceOrLogicalNot(node.Value),
            };

            var expression = node.Value;
            var cursor = 0;

            try
            {
                foreach (var token in reader.ReadToEnd(expression, isPropertyName ? EvaluationMode.PropertyName : EvaluationMode.PropertyValue))
                {
                    if (!(token.Span is ExpressionSpan span))
                    {
                        continue;
                    }

                    var (start, end) = Adjust(expression, token, span, cursor);

                    cursor = Math.Max(cursor, end);
                    result.Tokens.Add(new ExpressionTokenInfo
                    {
                        Category = token.Category.ToString(),
                        Start = ToDocumentOffset(node, start),
                        End = ToDocumentOffset(node, end),
                    });
                }
            }
            catch (JoltException ex)
            {
                var errorOffset = ex.Span is ExpressionSpan errorSpan ? errorSpan.Start : cursor;

                result.Error = new ExpressionTokenError { Message = ex.Message, Offset = ToDocumentOffset(node, errorOffset) };
            }

            return result;
        }

        /// <summary>
        /// Finds the string whose text contains the offset (from just after its opening quote to its closing quote).
        /// </summary>
        private static (JsonStringSyntax Node, bool IsPropertyName)? FindString(JsonSyntaxNode node, int offset, bool isPropertyName)
        {
            if (offset < node.Start || offset > node.End)
            {
                return null;
            }

            switch (node)
            {
                case JsonStringSyntax text:
                    return offset > text.Start && offset < text.End ? (text, isPropertyName) : ((JsonStringSyntax, bool)?)null;

                case JsonObjectSyntax obj:
                    foreach (var property in obj.Properties)
                    {
                        var found = FindString(property.Key, offset, isPropertyName: true) ?? FindString(property.Value, offset, isPropertyName: false);

                        if (found != null)
                        {
                            return found;
                        }
                    }

                    return null;

                case JsonArraySyntax array:
                    foreach (var item in array.Items)
                    {
                        var found = FindString(item, offset, isPropertyName: false);

                        if (found != null)
                        {
                            return found;
                        }
                    }

                    return null;

                default:
                    return null;
            }
        }

        /// <summary>
        /// Gets where a token is within the expression. Jolt's spans for some tokens are worked out from what was read
        /// for them, and leave out an operator before them, so those are found again from the token's value, starting
        /// where the previous token ended.
        /// </summary>
        private static (int Start, int End) Adjust(string expression, ExpressionToken token, ExpressionSpan span, int cursor)
        {
            switch (token.Category)
            {
                case ExpressionTokenCategory.StartOfPipedMethodCall:
                case ExpressionTokenCategory.StartOfNullConditionalPipedMethodCall:
                {
                    // The "#" after "->" or "?->".
                    var arrow = expression.LastIndexOf(Arrow, Math.Max(0, span.Start - 1), StringComparison.Ordinal);

                    if (arrow < cursor)
                    {
                        return (span.Start, span.End);
                    }

                    var start = arrow > 0 && expression[arrow - 1] == ExpressionToken.QuestionMark ? arrow - 1 : arrow;

                    return (start, span.End);
                }

                case ExpressionTokenCategory.PropertyDereference:
                case ExpressionTokenCategory.NullSafePropertyDereference:
                {
                    var name = token.Value ?? string.Empty;
                    var index = name.Length == 0 ? -1 : expression.IndexOf(name, cursor, StringComparison.Ordinal);

                    if (index <= 0 || expression[index - 1] != ExpressionToken.Dot)
                    {
                        return (span.Start, span.End);
                    }

                    var start = index > 1 && expression[index - 2] == ExpressionToken.QuestionMark ? index - 2 : index - 1;

                    return (start, index + name.Length);
                }

                case ExpressionTokenCategory.RangeExpressionOperator:
                {
                    var index = expression.IndexOf(RangeOperator, cursor, StringComparison.Ordinal);

                    return index < 0 ? (span.Start, span.End) : (index, index + RangeOperator.Length);
                }

                default:
                    return (span.Start, span.End);
            }
        }

        private static int ToDocumentOffset(JsonStringSyntax node, int index) =>
            node.RawOffsets[Math.Max(0, Math.Min(index, node.RawOffsets.Length - 1))];
    }
}
