using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Jolt.Library.StandardLibrary
{
    [IncludeInStandardLibrary]
    internal static class StringAndArrayMethods
    {
        [JoltLibraryMethod("toUpperCase")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? ToUpperCase([JoltSupportedTypes(JoltTypes.String)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var upper = resolved switch
            {
                string text => text.ToUpper(),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().ToUpper(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to convert to upper case for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(upper);
        }

        [JoltLibraryMethod("toLowerCase")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? ToLowerCase([JoltSupportedTypes(JoltTypes.String)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var upper = resolved switch
            {
                string text => text.ToLower(),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().ToLower(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to convert to lower case for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(upper);
        }

        [JoltLibraryMethod("trim")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? Trim([JoltSupportedTypes(JoltTypes.String)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var trimmed = resolved switch
            {
                string text => text.Trim(),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().Trim(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to trim for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(trimmed);
        }

        [JoltLibraryMethod("trimStart")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? TrimStart([JoltSupportedTypes(JoltTypes.String)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var trimmed = resolved switch
            {
                string text => text.TrimStart(),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().TrimStart(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to trim start for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(trimmed);
        }

        [JoltLibraryMethod("trimEnd")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? TrimEnd([JoltSupportedTypes(JoltTypes.String)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var trimmed = resolved switch
            {
                string text => text.TrimEnd(),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().TrimEnd(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to trim end for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(trimmed);
        }

        /// <summary>
        /// Pads the start of a string (or a number's text) with the padding, a space unless given, repeated as many times
        /// as it takes to reach the length and cut off to fit (e.g. 'abc' padded to 10 with '123' is '1231231abc'). A
        /// string that's already at least the length is unchanged.
        /// </summary>
        [JoltLibraryMethod("padStart")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? PadStart([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, [JoltSupportedTypes(JoltTypes.Integer)] object length, [JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] [OptionalParameter(default)] object? padding, EvaluationContext context)
        {
            return Pad(value, length, padding, "padStart", isAtStart: true, context);
        }

        /// <summary>
        /// Pads the end of a string (or a number's text) with the padding, a space unless given, repeated as many times as
        /// it takes to reach the length and cut off to fit (e.g. 'abc' padded to 10 with '123' is 'abc1231231'). A string
        /// that's already at least the length is unchanged.
        /// </summary>
        [JoltLibraryMethod("padEnd")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? PadEnd([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, [JoltSupportedTypes(JoltTypes.Integer)] object length, [JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] [OptionalParameter(default)] object? padding, EvaluationContext context)
        {
            return Pad(value, length, padding, "padEnd", isAtStart: false, context);
        }

        /// <summary>
        /// Encodes a string (or a number's text) as Base64, from its UTF-8 bytes.
        /// </summary>
        [JoltLibraryMethod("encodeAsBase64")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? EncodeAsBase64([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, EvaluationContext context)
        {
            var bytes = ToUtf8Bytes(ResolveTextOf(value, "encodeAsBase64", context));

            return context.CreateTokenFrom(Convert.ToBase64String(bytes));
        }

        /// <summary>
        /// Encodes a string (or a number's text) as URL-safe Base64, from its UTF-8 bytes, which uses '-' and '_' in place
        /// of the '+' and '/' of standard Base64 and leaves out the '=' padding, as JSON web tokens do, so that it can be
        /// used in a URL or a file name as it is.
        /// </summary>
        [JoltLibraryMethod("encodeAsUrlSafeBase64")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? EncodeAsUrlSafeBase64([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, EvaluationContext context)
        {
            var bytes = ToUtf8Bytes(ResolveTextOf(value, "encodeAsUrlSafeBase64", context));
            var encoded = new StringBuilder(Convert.ToBase64String(bytes));

            var length = encoded.Length;

            while (length > 0 && encoded[length - 1] == '=')
            {
                length--;
            }

            encoded.Length = length;
            encoded.Replace('+', '-').Replace('/', '_');

            return context.CreateTokenFrom(encoded.ToString());
        }

        /// <summary>
        /// Encodes a string (or a number's text) for use in a URL, as RFC 3986 percent-encodes it: each UTF-8 byte of any
        /// character other than a letter, a digit, '-', '.', '_' or '~' is written as '%' and two uppercase hexadecimal
        /// digits (e.g. a space is '%20'), so it's safe within a path segment or a query string's name or value.
        /// </summary>
        /// <remarks>
        /// This is written out rather than left to Uri.EscapeDataString, which has escaped different characters in
        /// different versions of .NET, so that the result is the same on each of them.
        /// </remarks>
        [JoltLibraryMethod("encodeAsUrl")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? EncodeAsUrl([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, EvaluationContext context)
        {
            const string HexDigits = "0123456789ABCDEF";

            var bytes = ToUtf8Bytes(ResolveTextOf(value, "encodeAsUrl", context));
            var encoded = new StringBuilder(bytes.Length);

            foreach (var b in bytes)
            {
                var isUnreserved =
                    (b >= 'A' && b <= 'Z') ||
                    (b >= 'a' && b <= 'z') ||
                    (b >= '0' && b <= '9') ||
                    b == '-' || b == '.' || b == '_' || b == '~';

                if (isUnreserved)
                {
                    encoded.Append((char)b);
                }
                else
                {
                    encoded.Append('%').Append(HexDigits[b >> 4]).Append(HexDigits[b & 0xF]);
                }
            }

            return context.CreateTokenFrom(encoded.ToString());
        }

        /// <summary>
        /// Decodes a string from Base64 (as #encodeAsBase64 encodes it), or from URL-safe Base64 (which uses '-' and '_'
        /// in place of '+' and '/', as JSON web tokens do), giving the text of its UTF-8 bytes. The '=' padding at the
        /// end can be left out, and whitespace is ignored. Base64 that isn't valid, that mixes the characters of the two
        /// alphabets, or whose bytes aren't UTF-8 text (e.g. an image), is an error.
        /// </summary>
        [JoltLibraryMethod("decodeFromBase64")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? DecodeFromBase64([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, EvaluationContext context)
        {
            var text = ResolveTextOf(value, "decodeFromBase64", context);
            var bytes = FromBase64Text(text);

            return context.CreateTokenFrom(FromUtf8Bytes(bytes, text, "decodeFromBase64"));
        }

        /// <summary>
        /// Gets the bytes of standard or URL-safe Base64, with or without its padding, by rewriting it as standard,
        /// padded Base64 for Convert.FromBase64String.
        /// </summary>
        private static byte[] FromBase64Text(string text)
        {
            var standard = new StringBuilder(text.Length + 2);
            var isStandard = false;
            var isUrlSafe = false;
            var hasPadding = false;

            foreach (var character in text)
            {
                switch (character)
                {
                    case ' ':
                    case '\t':
                    case '\r':
                    case '\n':
                        continue;
                    case '+':
                    case '/':
                        isStandard = true;
                        standard.Append(character);
                        break;
                    case '-':
                        isUrlSafe = true;
                        standard.Append('+');
                        break;
                    case '_':
                        isUrlSafe = true;
                        standard.Append('/');
                        break;
                    case '=':
                        hasPadding = true;
                        standard.Append(character);
                        break;
                    default:
                        standard.Append(character);
                        break;
                }
            }

            if (isStandard && isUrlSafe)
            {
                throw new ArgumentOutOfRangeException("value", $"Unable to decode '{Abbreviate(text)}' from Base64 with method 'decodeFromBase64', it mixes the '+' and '/' of standard Base64 with the '-' and '_' of URL-safe Base64");
            }

            // Padding that's left out is added back, though a length one more than a multiple of four can't be Base64
            // with or without it, and is left for Convert to reject. Padding that's given has to be complete.

            if (!hasPadding)
            {
                switch (standard.Length % 4)
                {
                    case 2: standard.Append("=="); break;
                    case 3: standard.Append('='); break;
                }
            }

            try
            {
                return Convert.FromBase64String(standard.ToString());
            }
            catch (FormatException)
            {
                throw new ArgumentOutOfRangeException("value", $"Unable to decode '{Abbreviate(text)}' from Base64 with method 'decodeFromBase64', it isn't valid Base64");
            }
        }

        /// <summary>
        /// Decodes a string that's percent-encoded for use in a URL (as #encodeAsUrl encodes it), giving the text of the
        /// UTF-8 bytes that each '%' and two hexadecimal digits stand for, along with any other characters as they are.
        /// A '+' is kept as it is rather than read as a space, which only HTML form data uses it for.
        /// </summary>
        /// <remarks>
        /// A '%' without two hexadecimal digits after it, or bytes that aren't UTF-8 text, is an error, where
        /// Uri.UnescapeDataString would quietly leave it as it is.
        /// </remarks>
        [JoltLibraryMethod("decodeFromUrl")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? DecodeFromUrl([JoltSupportedTypes(JoltTypes.String | JoltTypes.Number)] object? value, EvaluationContext context)
        {
            var text = ResolveTextOf(value, "decodeFromUrl", context);

            if (text.IndexOf('%') < 0)
            {
                return context.CreateTokenFrom(text);
            }

            var bytes = new List<byte>(text.Length);
            var runStart = 0;

            void AddRunUpTo(int end)
            {
                // The characters between escapes are kept as their own UTF-8 bytes, which is taken in runs so that a
                // surrogate pair is never split.

                if (end > runStart)
                {
                    bytes.AddRange(Encoding.UTF8.GetBytes(text.Substring(runStart, end - runStart)));
                }
            }

            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '%')
                {
                    continue;
                }

                AddRunUpTo(i);

                if (i + 2 >= text.Length || !IsHexDigit(text[i + 1]) || !IsHexDigit(text[i + 2]))
                {
                    var escape = text.Substring(i, Math.Min(3, text.Length - i));

                    throw new ArgumentOutOfRangeException(nameof(value), $"Unable to decode '{Abbreviate(text)}' from a URL with method 'decodeFromUrl', the '%' at position {i} must be followed by two hexadecimal digits but was '{escape}'");
                }

                bytes.Add((byte)((HexValueOf(text[i + 1]) << 4) | HexValueOf(text[i + 2])));

                i += 2;
                runStart = i + 1;
            }

            AddRunUpTo(text.Length);

            return context.CreateTokenFrom(FromUtf8Bytes(bytes.ToArray(), text, "decodeFromUrl"));
        }

        /// <summary>
        /// Shortens text quoted in an error message, since encoded text (e.g. Base64) can be long.
        /// </summary>
        private static string Abbreviate(string text)
        {
            const int MaximumLength = 50;

            return text.Length <= MaximumLength ? text : text.Substring(0, MaximumLength) + "...";
        }

        private static bool IsHexDigit(char c) => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');

        private static int HexValueOf(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

        private static string FromUtf8Bytes(byte[] bytes, string encodedText, string methodName)
        {
            // Bytes that aren't UTF-8 text are an error, rather than being quietly given as replacement characters,
            // since the text could then never be encoded back to what it was.

            try
            {
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw new ArgumentOutOfRangeException("value", $"Unable to decode '{Abbreviate(encodedText)}' with method '{methodName}', it doesn't decode to UTF-8 text");
            }
        }

        private static IJsonToken? Pad(object? value, object length, object? padding, string methodName, bool isAtStart, EvaluationContext context)
        {
            var text = ResolveTextOf(value, methodName, context);
            var requestedLength = context.ResolveWholeNumberArgument(length, nameof(length), methodName);

            if (requestedLength > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(length), $"Unable to pad to a length of {requestedLength} with method '{methodName}', the length can be at most {int.MaxValue}");
            }

            // Padding that isn't given (or is null) is a space. It's resolved as a string, so a number's digits can pad
            // as well (e.g. #padStart($.id, 5, 0)).

            var paddingText = padding is null ? " " : context.ResolveArgumentOf<string>(padding) ?? " ";

            if (paddingText.Length == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(padding), $"Unable to pad with an empty string with method '{methodName}', the padding must have at least one character");
            }

            var paddingLength = (int)requestedLength - text.Length;

            if (paddingLength <= 0)
            {
                return context.CreateTokenFrom(text);
            }

            var padded = new StringBuilder((int)requestedLength);

            if (!isAtStart)
            {
                padded.Append(text);
            }

            for (var i = 0; i < paddingLength; i++)
            {
                padded.Append(paddingText[i % paddingText.Length]);
            }

            if (isAtStart)
            {
                padded.Append(text);
            }

            return context.CreateTokenFrom(padded.ToString());
        }

        /// <summary>
        /// Resolves a value to text for the string methods that also accept numbers, giving a number as its digits in
        /// the invariant culture (e.g. 1.5 rather than 1,5), so that a result is the same on each machine.
        /// </summary>
        private static string ResolveTextOf(object? value, string methodName, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            return resolved switch
            {
                string text => text,
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>(),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.Number => Convert.ToString(jsonValue.ToTypeOf<object>(), CultureInfo.InvariantCulture),
                IConvertible convertible when IsNumeric(convertible.GetTypeCode()) => Convert.ToString(convertible, CultureInfo.InvariantCulture),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to use {DescribeValueType(resolved)} with method '{methodName}', the value must be a string or a number")
            };
        }

        private static byte[] ToUtf8Bytes(string text)
        {
            // Half of a surrogate pair (e.g. from taking the first character of an emoji) has no UTF-8 bytes, so it's
            // encoded as the replacement character (U+FFFD), as .NET encodes it. The System.Text.Json context already
            // gives it as that character, so this gives the same result in each context rather than an error in one.

            return Encoding.UTF8.GetBytes(text);
        }

        [JoltLibraryMethod("replace")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? Replace([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String)] object searchText, [JoltSupportedTypes(JoltTypes.String)] object replacementText, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var search = context.ResolveArgumentOf<string>(searchText);
            var replacement = context.ResolveArgumentOf<string>(replacementText);

            var replaced = resolved switch
            {
                string text => text.Replace(search, replacement),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().Replace(search, replacement),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to replace for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(replaced);
        }

        [JoltLibraryMethod("startsWith")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? StartsWith([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String)] object searchText, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateTokenFrom(false);
            }

            var search = context.ResolveArgumentOf<string>(searchText);

            var startsWith = resolved switch
            {
                string text => text.StartsWith(search),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().StartsWith(search),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to check start for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(startsWith);
        }

        [JoltLibraryMethod("endsWith")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? EndsWith([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String)] object searchText, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateTokenFrom(false);
            }

            var search = context.ResolveArgumentOf<string>(searchText);

            var endsWith = resolved switch
            {
                string text => text.EndsWith(search),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().EndsWith(search),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to check end for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(endsWith);
        }

        [JoltLibraryMethod("reverse")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String | JoltTypes.Array)]
        public static IJsonToken? Reverse([JoltSupportedTypes(JoltTypes.String | JoltTypes.Array)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }
            var resultToken = context.CreateTokenFrom(resolved);

            var reversed = resultToken switch
            {
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => context.CreateTokenFrom(new string(jsonValue.ToTypeOf<string>().Reverse().ToArray())),
                IJsonArray array => context.CreateArrayFrom(array.Reverse().ToArray()),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to reverse for unsupported object type '{value?.GetType()}'")
            };

            return reversed;
        }

        [JoltLibraryMethod("flatten")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Array)]
        public static IJsonToken? Flatten([JoltSupportedTypes(JoltTypes.Array)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateEmptyArray();
            }
            var resultToken = context.CreateTokenFrom(resolved);

            IEnumerable<IJsonToken> FlattenRecursive(IJsonArray array)
            {
                foreach (var item in array)
                {
                    if (item is IJsonArray nestedArray)
                    {
                        foreach (var flatItem in FlattenRecursive(nestedArray))
                        {
                            yield return flatItem;
                        }
                    }
                    else
                    {
                        yield return item;
                    }
                }
            }

            var flattened = resultToken switch
            {
                IJsonArray array => context.CreateArrayFrom(FlattenRecursive(array).ToArray()),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to flatten for unsupported object type '{value?.GetType()}'")
            };

            return flattened;
        }

        [JoltLibraryMethod("indexOf")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? IndexOf([JoltSupportedTypes(JoltTypes.String | JoltTypes.Array)] object? value, [JoltSupportedTypes(JoltTypes.AnyOrNull)] [LambdaVariables("x")] object search, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            // A lambda finds the first element of an array that matches it, rather than an element equal to a value.

            if (search is LambdaMethod condition)
            {
                var matchingIndex = resolved switch
                {
                    IJsonArray array => new QueryMethods(array, condition).IndexOf(context),
                    _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to find the index of an element matching a lambda in unsupported object type '{resolved.GetType()}', which must be an array")
                };

                return context.CreateTokenFrom(matchingIndex);
            }

            var index = resolved switch
            {
                string text => text.IndexOf(context.ResolveArgumentOf<string>(search)),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().IndexOf(context.ResolveArgumentOf<string>(search)),
                IJsonArray array => IndexOfElement(array, context.CreateTokenFrom(context.ResolveArgumentOf<object>(search))),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to get index for unsupported object type '{resolved.GetType()}'")
            };

            return context.CreateTokenFrom(index);
        }

        /// <summary>
        /// Gets the index of the first element of an array that's equal to the given one, comparing their JSON values as
        /// #union, #intersect, #except and #distinct do (e.g. 1 and 1.0 are equal, as are objects with the same properties
        /// in any order), or -1 when none is.
        /// </summary>
        private static int IndexOfElement(IJsonArray array, IJsonToken? element)
        {
            var index = 0;

            foreach (var item in array)
            {
                if (JsonContentComparer.Instance.Equals(item, element))
                {
                    return index;
                }

                index++;
            }

            return -1;
        }

        private static void EnsureWithinBounds(Range range, string valueKind, int length, EvaluationContext context)
        {
            static string Describe(Index index) => index.IsFromEnd ? $"^{index.Value}" : index.Value.ToString(CultureInfo.InvariantCulture);

            var start = range.Start.GetOffset(length);
            var end = range.End.GetOffset(length);

            if (start < 0 || end > length || start > end)
            {
                throw context.CreateExecutionErrorFor<ExpressionEvaluator>(ExceptionCode.UnableToSliceOutsideOfBounds, $"{Describe(range.Start)}..{(range.End.IsFromEnd && range.End.Value == 0 ? string.Empty : Describe(range.End))}", valueKind, length);
            }
        }

        [JoltLibraryMethod("substring")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? Substring([JoltSupportedTypes(JoltTypes.String)] object? value, Range range, EvaluationContext context)
        {
            static string AsString(IJsonValue token) => token.AsValue().ToTypeOf<string>();

            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var text = resolved switch
            {
                string literal => literal,
                IJsonValue token when token.AsValue().ValueType == JsonValueType.String => AsString(token),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to get substring for unsupported object type '{value?.GetType()}'")
            };

            EnsureWithinBounds(range, "a string", text.Length, context);

            var content = text.Substring(range);

            return context.CreateTokenFrom(content);
        }

        [JoltLibraryMethod("contains")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Boolean)]
        public static IJsonToken? Contains([JoltSupportedTypes(JoltTypes.String | JoltTypes.Array)] object? instance, [JoltSupportedTypes(JoltTypes.AnyOrNull)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(instance);

            if (resolved is null)
            {
                return context.CreateTokenFrom(false);
            }

            var contains = resolved switch
            {
                string text => text.Contains(context.ResolveArgumentOf<string>(value)),
                IJsonArray array => IndexOfElement(array, context.CreateTokenFrom(context.ResolveArgumentOf<object>(value))) >= 0,
                IJsonValue token when token.ValueType == JsonValueType.String => token.AsValue().ToTypeOf<string>().Contains(context.ResolveArgumentOf<string>(value)),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to determine contents for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(contains);
        }

        [JoltLibraryMethod("length")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? Length([JoltSupportedTypes(JoltTypes.String | JoltTypes.Array)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }
            var resultToken = context.CreateTokenFrom(resolved);

            var length = resultToken switch
            {
                IJsonArray array => array.Count(),
                IJsonValue token when token.AsValue().ValueType == JsonValueType.String => token.AsValue().ToTypeOf<string>().Length,
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to get length for unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(length);
        }

        [JoltLibraryMethod("slice")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Array)]
        public static IJsonToken? Slice([JoltSupportedTypes(JoltTypes.Array)] object? value, Range range, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<IJsonArray>(value);

            if (resolved is null)
            {
                return context.CreateEmptyArray();
            }

            var elements = resolved switch
            {
                object[] array => array,
                IJsonArray array => array.ToArray(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to slice unsupported object type '{value?.GetType()}'")
            };

            EnsureWithinBounds(range, "an array", elements.Length, context);

            var content = RuntimeHelpers.GetSubArray(elements, range);

            return context.CreateTokenFrom(content);
        }

        [JoltLibraryMethod("append")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String | JoltTypes.Array | JoltTypes.Object)]
        public static IJsonToken? Append([JoltSupportedTypes(JoltTypes.String | JoltTypes.Array | JoltTypes.Object)] object? value, [JoltSupportedTypes(JoltTypes.Any)] [VariadicEvaluation] object[]? additionalValues, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<object>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            IJsonToken? resultToken = context.CreateTokenFrom(resolved);

            foreach (var additionalValue in additionalValues ?? Enumerable.Empty<object>())
            {
                var resolvedValue = context.ResolveValueOf<object>(additionalValue);

                // An array is appended element by element, while any other value is appended to an array as a single element.

                resultToken = (resultToken, resolvedValue) switch
                {
                    (IJsonArray first, IJsonArray second) => context.CreateArrayFrom(first.Concat(second).ToArray()),
                    (IJsonArray first, var second) => context.CreateArrayFrom(first.Concat(new[] { context.CreateTokenFrom(second) }).ToArray()),
                    (IJsonObject first, IJsonObject second) => context.CreateObjectFrom(first.Concat(second).ToArray()),
                    (IEnumerable<object> first, IEnumerable<object> second) => context.CreateTokenFrom(first.Concat(second).ToArray()),
                    (IJsonValue first, string second) when first.IsString() => context.CreateTokenFrom($"{first.ToTypeOf<string>()}{second}"),
                    (IJsonValue first, IJsonValue second) when first.IsString() && second.IsString() => context.CreateTokenFrom($"{first}{second}"),
                    _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to append with unsupported object types '{resultToken?.GetType()}' and '{resolvedValue?.GetType()}'")
                };
            }

            return resultToken;
        }

        [JoltLibraryMethod("joinWith")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyName | LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? JoinWith([JoltSupportedTypes(JoltTypes.Array)] object? value, [JoltSupportedTypes(JoltTypes.String)] object delimiter, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<IJsonArray>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var separator = context.ResolveArgumentOf<string>(delimiter);

            var joined = resolved switch
            {
                IEnumerable<string> strings => string.Join(separator, strings),
                IJsonArray array when array.ContainsOnlyStrings() => string.Join(separator, array.Select(x => x.AsValue().ToTypeOf<string>())),
                IJsonArray array => string.Join(separator, array.Select(x => x.AsValue().ToTypeOf<object>()?.ToString())),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to join with unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(joined);
        }

        [JoltLibraryMethod("splitOn")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Array)]
        public static IJsonToken? SplitOn([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String)] object delimiter, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var separator = context.ResolveArgumentOf<string>(delimiter);

            var split = resolved switch
            {
                string text => text.Split(separator),
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>().Split(separator),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to split with unsupported object type '{value?.GetType()}'")
            };

            return context.CreateTokenFrom(split);
        }

        [JoltLibraryMethod("parseDateTime")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? ParseDateTime([JoltSupportedTypes(JoltTypes.String)] object? value, [JoltSupportedTypes(JoltTypes.String | JoltTypes.Null)] object? format, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }
            var formatStr = context.ResolveArgumentOf<string>(format);

            try
            {
                var dateTime = resolved switch
                {
                    string text when formatStr != null => DateTime.ParseExact(text, formatStr, System.Globalization.CultureInfo.InvariantCulture),
                    IJsonValue jsonValue when formatStr != null && jsonValue.ValueType == JsonValueType.String => DateTime.ParseExact(jsonValue.ToTypeOf<string>(), formatStr, System.Globalization.CultureInfo.InvariantCulture),
                    string text => DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                    IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => DateTime.Parse(jsonValue.ToTypeOf<string>(), System.Globalization.CultureInfo.InvariantCulture),
                    _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to parse date time for unsupported object type '{value?.GetType()}'")
                };

                return context.CreateTokenFrom(dateTime.ToString("O"));
            }
            catch (FormatException ex)
            {
                throw new ArgumentOutOfRangeException(nameof(value), $"Unable to parse date time with format '{formatStr}': {ex.Message}");
            }
        }

        [JoltLibraryMethod("formatDateTime")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.String)]
        public static IJsonToken? FormatDateTime([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.String)] object format, EvaluationContext context)
        {
            var dateTime = ResolveDateTimeText(value, "the value", "format date time", context, out _);
            var formatStr = context.ResolveArgumentOf<string>(format);

            try
            {
                // It's formatted at the offset it was written with (or UTC without one), so its date and time are as
                // written, and with the invariant culture, so that names (e.g. of months) are the same on each machine.

                return context.CreateTokenFrom(dateTime.ToString(formatStr, CultureInfo.InvariantCulture));
            }
            catch (FormatException ex)
            {
                throw new ArgumentOutOfRangeException(nameof(format), $"Unable to format date time with format '{formatStr}': {ex.Message}");
            }
        }

        [JoltLibraryMethod("currentDateTime")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? CurrentDateTime(EvaluationContext context)
        {
            return context.CreateTokenFrom(DateTime.Now.ToString("O"));
        }

        [JoltLibraryMethod("currentDateTimeUtc")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? CurrentDateTimeUtc(EvaluationContext context)
        {
            return context.CreateTokenFrom(DateTime.UtcNow.ToString("O"));
        }

        [JoltLibraryMethod("addYears")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? AddYears([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.Integer)] object years, EvaluationContext context)
        {
            return AddToDateTime(value, years, "years", mustBeWhole: true, (dateTime, amount) => dateTime.AddYears((int)amount), context);
        }

        [JoltLibraryMethod("addMonths")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? AddMonths([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.Integer)] object months, EvaluationContext context)
        {
            return AddToDateTime(value, months, "months", mustBeWhole: true, (dateTime, amount) => dateTime.AddMonths((int)amount), context);
        }

        [JoltLibraryMethod("addDays")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? AddDays([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.Number)] object days, EvaluationContext context)
        {
            return AddToDateTime(value, days, "days", mustBeWhole: false, (dateTime, amount) => dateTime.AddDays(amount), context);
        }

        [JoltLibraryMethod("addHours")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? AddHours([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.Number)] object hours, EvaluationContext context)
        {
            return AddToDateTime(value, hours, "hours", mustBeWhole: false, (dateTime, amount) => dateTime.AddHours(amount), context);
        }

        [JoltLibraryMethod("addMinutes")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? AddMinutes([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.Number)] object minutes, EvaluationContext context)
        {
            return AddToDateTime(value, minutes, "minutes", mustBeWhole: false, (dateTime, amount) => dateTime.AddMinutes(amount), context);
        }

        [JoltLibraryMethod("addSeconds")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.DateTimeString)]
        public static IJsonToken? AddSeconds([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, [JoltSupportedTypes(JoltTypes.Number)] object seconds, EvaluationContext context)
        {
            return AddToDateTime(value, seconds, "seconds", mustBeWhole: false, (dateTime, amount) => dateTime.AddSeconds(amount), context);
        }

        [JoltLibraryMethod("toEpoch")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? ToEpoch([JoltSupportedTypes(JoltTypes.DateTimeString)] object? value, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var text = resolved switch
            {
                string literal => literal,
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>(),
                _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to convert unsupported object type '{value?.GetType()}' to a Unix epoch time")
            };

            try
            {
                // The epoch is in UTC, so a date and time without an offset (e.g. "2024-01-15T10:30:00") is taken to be in
                // UTC rather than in the machine's time zone, which would give a different result on each machine.

                var dateTime = DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

                return context.CreateTokenFrom(dateTime.ToUnixTimeSeconds());
            }
            catch (FormatException ex)
            {
                throw new ArgumentOutOfRangeException(nameof(value), $"Unable to convert '{text}' to a Unix epoch time: {ex.Message}");
            }
        }

        /// <summary>
        /// Gets the number of ticks (100 nanosecond intervals) between two dates and times given as strings, with or without
        /// an offset, as a non-negative whole number, so the order of the two doesn't matter. Each one without an offset is
        /// taken to be in UTC, as with toEpoch, so that the result is the same on each machine.
        /// </summary>
        [JoltLibraryMethod("ticksBetween")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        [return: JoltSupportedTypes(JoltTypes.Integer)]
        public static IJsonToken? TicksBetween([JoltSupportedTypes(JoltTypes.DateTimeString)] object? start, [JoltSupportedTypes(JoltTypes.DateTimeString)] object? end, EvaluationContext context)
        {
            var startDateTime = ResolveDateTimeOffset(start, nameof(start), context);
            var endDateTime = ResolveDateTimeOffset(end, nameof(end), context);

            // The difference between any two DateTimeOffset values fits within a long, so this can't overflow.

            return context.CreateTokenFrom(Math.Abs((endDateTime - startDateTime).Ticks));
        }

        /// <summary>
        /// Resolves an argument to a date and time from a string, taking one without an offset to be in UTC.
        /// </summary>
        private static DateTimeOffset ResolveDateTimeOffset(object? value, string parameterName, EvaluationContext context)
        {
            return ResolveDateTimeText(value, $"the {parameterName}", "get ticks between date times", context, out _);
        }

        /// <summary>
        /// How a date and time string gave its offset, so that a result can be given back in the same form.
        /// </summary>
        private enum DateTimeOffsetForm
        {
            /// <summary>Without an offset (e.g. "2024-01-15T10:30:00"), which is taken to be in UTC.</summary>
            None,

            /// <summary>In UTC with a "Z" (e.g. "2024-01-15T10:30:00Z").</summary>
            Utc,

            /// <summary>With a numeric offset (e.g. "2024-01-15T12:30:00+02:00").</summary>
            Numeric
        }

        /// <summary>
        /// Resolves an argument to a date and time from a string, as #toEpoch and #ticksBetween read one: with the
        /// invariant culture, and taking one without an offset to be in UTC rather than in the machine's time zone, so
        /// that a result is the same on each machine. The offset is kept as it was written, rather than converted.
        /// </summary>
        private static DateTimeOffset ResolveDateTimeText(object? value, string subject, string action, EvaluationContext context, out DateTimeOffsetForm form)
        {
            var resolved = context.ResolveValueOf<string>(value);
            var parameterName = subject.Substring(subject.LastIndexOf(' ') + 1);

            var text = resolved switch
            {
                string literal => literal,
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>(),
                _ => throw new ArgumentOutOfRangeException(parameterName, $"Unable to {action}, {subject} must be a date time string but was {DescribeValueType(resolved)}")
            };

            try
            {
                var dateTime = DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

                // Adjusting to UTC gives a kind of UTC only to a date and time with an offset of its own, without
                // converting it to the machine's time zone (which could take it out of range) to find out.

                var hasOffset = DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal).Kind == DateTimeKind.Utc;
                var trimmed = text.TrimEnd();

                form = !hasOffset
                    ? DateTimeOffsetForm.None
                    : trimmed.EndsWith("Z", StringComparison.OrdinalIgnoreCase) ? DateTimeOffsetForm.Utc : DateTimeOffsetForm.Numeric;

                return dateTime;
            }
            catch (FormatException ex)
            {
                throw new ArgumentOutOfRangeException(parameterName, $"Unable to {action}, {subject} '{text}' is not a valid date time: {ex.Message}");
            }
            catch (ArgumentOutOfRangeException ex)
            {
                // A date and time near the ends of the supported range can fall outside of it once its offset is applied.

                throw new ArgumentOutOfRangeException(parameterName, $"Unable to {action}, {subject} '{text}' is outside of the supported range of date times: {ex.Message}");
            }
        }

        /// <summary>
        /// Gives a date and time as an ISO 8601 string in the form its offset was given in: without one, with a "Z", or
        /// with the same numeric offset.
        /// </summary>
        private static string ToIsoText(DateTimeOffset dateTime, DateTimeOffsetForm form)
        {
            return form switch
            {
                DateTimeOffsetForm.None => dateTime.DateTime.ToString("O", CultureInfo.InvariantCulture),
                DateTimeOffsetForm.Utc => dateTime.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                _ => dateTime.ToString("O", CultureInfo.InvariantCulture)
            };
        }

        /// <summary>
        /// Describes the type of a value that isn't a string (e.g. "a number"), for an error message.
        /// </summary>
        private static string DescribeValueType(object? value)
        {
            return value switch
            {
                IJsonToken token when token.Type == JsonTokenType.Array => "an array",
                IJsonToken token when token.Type == JsonTokenType.Object => "an object",
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.Number => "a number",
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.Boolean => "a boolean",
                bool _ => "a boolean",
                IConvertible convertible when IsNumeric(convertible.GetTypeCode()) => "a number",
                _ => $"an unsupported object type '{value?.GetType()}'"
            };
        }

        private static bool IsNumeric(TypeCode typeCode)
        {
            return typeCode >= TypeCode.SByte && typeCode <= TypeCode.Decimal;
        }

        /// <summary>
        /// Adds an amount of a unit (e.g. days) to a date and time given as a string, which may be negative to subtract
        /// it, and gives the result as an ISO 8601 string with the offset written as it was given (or without one). One
        /// without an offset is taken to be in UTC, as with #toEpoch, so that the result is the same on each machine.
        /// </summary>
        private static IJsonToken? AddToDateTime(object? value, object amount, string unitName, bool mustBeWhole, Func<DateTimeOffset, double, DateTimeOffset> add, EvaluationContext context)
        {
            var dateTime = ResolveDateTimeText(value, "the value", $"add {unitName} to date time", context, out var form);
            var amountValue = context.ResolveArgumentOf<double>(amount);

            if (mustBeWhole)
            {
                amountValue = ToWholeNumber(amountValue, unitName);
            }

            try
            {
                return context.CreateTokenFrom(ToIsoText(add(dateTime, amountValue), form));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is OverflowException)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), $"Unable to add {amountValue.ToString(CultureInfo.InvariantCulture)} {unitName} to date time '{ToIsoText(dateTime, form)}', the result is outside of the supported range of date times");
            }
        }

        /// <summary>
        /// Gets an amount of a unit that .NET only adds whole amounts of (months and years), which isn't rounded, since
        /// a part of a month or year has no fixed length.
        /// </summary>
        private static int ToWholeNumber(double amount, string unitName)
        {
            if (amount != Math.Truncate(amount) || amount < int.MinValue || amount > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), $"Unable to add {amount} {unitName} to date time, {unitName} must be a whole number");
            }

            return (int)amount;
        }
    }
}
