using System;
using System.Collections.Generic;
using System.Text;

namespace Jolt.Parsing
{
    public sealed class ExpressionToken
    {
        public const char OpenParentheses = '(';
        public const char CloseParentheses = ')';
        public const char Hash = '#';
        public const char Comma = ',';
        public const char SingleQuote = '\'';
        public const char DollarSign = '$';
        public const char Whitespace = ' ';
        public const char ArrowBody = '-';
        public const char ArrowHead = '>';
        public const char Equal = '=';
        public const char Plus = '+';
        public const char Minus = '-';
        public const char GreaterThan = '>';
        public const char LessThan = '<';
        public const char Star = '*';
        public const char ForwardSlash = '/';
        public const char Percent = '%';
        public const char Not = '!';
        public const char DecimalPoint = '.';
        public const char RangeEndIndexer = '^';
        public const char At = '@';
        public const char Colon = ':';
        public const char Dot = '.';
        public const string In = "in";
        public const string As = "as";
        public const string Array = "array";
        public const string Into = "into";
        public const string Integer = "integer";
        public const char LetterI = 'i';
        public const char LetterA = 'a';
        public const char Semicolon = ';';
        public const char OpenSquareBracket = '[';
        public const char CloseSquareBracket = ']';
        public const char Caret = '^';
        public const char QuestionMark = '?';
        public const string NullLiteral = null;
        public const char And = '&';
        public const char Or = '|';
        public const char OpenCurlyBrace = '{';
        public const char CloseCurlyBrace = '}';
        public const char Discard = '_';

        public string Value { get; }
        public ExpressionTokenCategory Category { get; }
        public bool ProvidesNullSafeAccess { get; }

        /// <summary>
        /// Gets the location of this token within the expression it was read from, when known.
        /// </summary>
        public ExpressionSpan? Span { get; internal set; }

        public ExpressionToken(string value, ExpressionTokenCategory category, bool providesNullSafeAccess = false)
        {
            Value = value;
            Category = category;
            ProvidesNullSafeAccess = providesNullSafeAccess;
        }
    }
}
