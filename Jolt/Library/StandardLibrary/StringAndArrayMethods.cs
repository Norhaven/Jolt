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
        public static IJsonToken? ToUpperCase(object? value, EvaluationContext context)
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
        public static IJsonToken? ToLowerCase(object? value, EvaluationContext context)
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
        public static IJsonToken? Trim(object? value, EvaluationContext context)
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
        public static IJsonToken? TrimStart(object? value, EvaluationContext context)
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
        public static IJsonToken? TrimEnd(object? value, EvaluationContext context)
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

        [JoltLibraryMethod("replace")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? Replace(object? value, object searchText, object replacementText, EvaluationContext context)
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
        public static IJsonToken? StartsWith(object? value, object searchText, EvaluationContext context)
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
        public static IJsonToken? EndsWith(object? value, object searchText, EvaluationContext context)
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
        public static IJsonToken? Reverse(object? value, EvaluationContext context)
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
        public static IJsonToken? Flatten(object? value, EvaluationContext context)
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
        public static IJsonToken? IndexOf(object? value, [LambdaVariables("x")] object search, EvaluationContext context)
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
        public static IJsonToken? Substring(object? value, Range range, EvaluationContext context)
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
        public static IJsonToken? Contains(object? instance, object? value, EvaluationContext context)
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
        public static IJsonToken? Length(object? value, EvaluationContext context)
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
        public static IJsonToken? Slice(object? value, Range range, EvaluationContext context)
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
        public static IJsonToken? Append(object? value, [VariadicEvaluation] object[]? additionalValues, EvaluationContext context)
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
        public static IJsonToken? JoinWith(object? value, object delimiter, EvaluationContext context)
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
        public static IJsonToken? SplitOn(object? value, object delimiter, EvaluationContext context)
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
        public static IJsonToken? ParseDateTime(object? value, object? format, EvaluationContext context)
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
        public static IJsonToken? FormatDateTime(object? value, object format, EvaluationContext context)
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
                    string text => DateTime.Parse(text),
                    IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => DateTime.Parse(jsonValue.ToTypeOf<string>()),
                    _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to format date time for unsupported object type '{value?.GetType()}'")
                };

                return context.CreateTokenFrom(dateTime.ToString(formatStr));
            }
            catch (FormatException ex)
            {
                throw new ArgumentOutOfRangeException(nameof(value), $"Unable to format date time with format '{formatStr}': {ex.Message}");
            }
        }

        [JoltLibraryMethod("currentDateTime")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? CurrentDateTime(EvaluationContext context)
        {
            return context.CreateTokenFrom(DateTime.Now.ToString("O"));
        }

        [JoltLibraryMethod("currentDateTimeUtc")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? CurrentDateTimeUtc(EvaluationContext context)
        {
            return context.CreateTokenFrom(DateTime.UtcNow.ToString("O"));
        }

        [JoltLibraryMethod("addYears")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? AddYears(object? value, object years, EvaluationContext context)
        {
            return AddToDateTime(value, years, "years", (dateTime, amount) => dateTime.AddYears(ToWholeNumber(amount, "years")), context);
        }

        [JoltLibraryMethod("addMonths")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? AddMonths(object? value, object months, EvaluationContext context)
        {
            return AddToDateTime(value, months, "months", (dateTime, amount) => dateTime.AddMonths(ToWholeNumber(amount, "months")), context);
        }

        [JoltLibraryMethod("addDays")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? AddDays(object? value, object days, EvaluationContext context)
        {
            return AddToDateTime(value, days, "days", (dateTime, amount) => dateTime.AddDays(amount), context);
        }

        [JoltLibraryMethod("addHours")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? AddHours(object? value, object hours, EvaluationContext context)
        {
            return AddToDateTime(value, hours, "hours", (dateTime, amount) => dateTime.AddHours(amount), context);
        }

        [JoltLibraryMethod("addMinutes")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? AddMinutes(object? value, object minutes, EvaluationContext context)
        {
            return AddToDateTime(value, minutes, "minutes", (dateTime, amount) => dateTime.AddMinutes(amount), context);
        }

        [JoltLibraryMethod("addSeconds")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? AddSeconds(object? value, object seconds, EvaluationContext context)
        {
            return AddToDateTime(value, seconds, "seconds", (dateTime, amount) => dateTime.AddSeconds(amount), context);
        }

        [JoltLibraryMethod("toEpoch")]
        [MethodIsValidOn(LibraryMethodTarget.PropertyValue)]
        public static IJsonToken? ToEpoch(object? value, EvaluationContext context)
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
        public static IJsonToken? TicksBetween(object? start, object? end, EvaluationContext context)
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
            var resolved = context.ResolveValueOf<string>(value);

            var text = resolved switch
            {
                string literal => literal,
                IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => jsonValue.ToTypeOf<string>(),
                _ => throw new ArgumentOutOfRangeException(parameterName, $"Unable to get ticks between date times, the {parameterName} must be a date time string but was {DescribeValueType(resolved)}")
            };

            try
            {
                return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            }
            catch (FormatException ex)
            {
                throw new ArgumentOutOfRangeException(parameterName, $"Unable to get ticks between date times, the {parameterName} '{text}' is not a valid date time: {ex.Message}");
            }
            catch (ArgumentOutOfRangeException ex)
            {
                // A date and time near the ends of the supported range can fall outside of it once its offset is applied.

                throw new ArgumentOutOfRangeException(parameterName, $"Unable to get ticks between date times, the {parameterName} '{text}' is outside of the supported range of date times: {ex.Message}");
            }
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
        /// it, and gives the result as an ISO 8601 string. A null date and time gives null.
        /// </summary>
        private static IJsonToken? AddToDateTime(object? value, object amount, string unitName, Func<DateTime, double, DateTime> add, EvaluationContext context)
        {
            var resolved = context.ResolveValueOf<string>(value);

            if (resolved is null)
            {
                return context.CreateNullToken();
            }

            var amountValue = context.ResolveArgumentOf<double>(amount);

            try
            {
                var dateTime = resolved switch
                {
                    string text => DateTime.Parse(text),
                    IJsonValue jsonValue when jsonValue.ValueType == JsonValueType.String => DateTime.Parse(jsonValue.ToTypeOf<string>()),
                    _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unable to add {unitName} to unsupported object type '{value?.GetType()}'")
                };

                return context.CreateTokenFrom(add(dateTime, amountValue).ToString("O"));
            }
            catch (OverflowException ex)
            {
                throw new ArgumentOutOfRangeException(nameof(value), $"Unable to add {amountValue} {unitName} to date time: {ex.Message}");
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
