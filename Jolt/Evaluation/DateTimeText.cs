using System;
using System.Globalization;

namespace Jolt.Evaluation
{
    /// <summary>
    /// Compares strings that hold ISO 8601 dates and times (e.g. "2024-01-15", "2024-01-15T10:30:00" or
    /// "2024-01-15T12:30:00+02:00") as the moments in time they represent, for the comparison operators. One without an
    /// offset is taken to be in UTC, as the date methods take it, so that a result is the same on each machine.
    /// </summary>
    /// <remarks>
    /// Only text in the ISO 8601 shape is treated as a date and time. Parsing anything .NET accepts would make strings
    /// that only resemble each other equal (e.g. "3/4" and "03/04", or "10:30" and "10:30:00", which is also given
    /// today's date), changing how ordinary strings compare.
    /// </remarks>
    internal static class DateTimeText
    {
        /// <summary>
        /// Gets whether two strings are equal, either as text or as the same moment in time. Text is compared first, and
        /// only two strings that differ as text and are both in the shape of a date and time are parsed.
        /// </summary>
        public static bool AreEqual(string left, string right)
        {
            if (string.Equals(left, right, StringComparison.Ordinal))
            {
                return true;
            }

            return TryCompare(left, right, out var comparison) && comparison == 0;
        }

        /// <summary>
        /// Compares two strings as moments in time, when both are dates and times, giving less than zero when the left
        /// one is earlier, zero when they're the same moment and greater than zero when it's later.
        /// </summary>
        public static bool TryCompare(string left, string right, out int comparison)
        {
            comparison = 0;

            // The shape of both is checked before either is parsed, since that's cheap and rules out most strings.

            if (!HasDateTimeShape(left) || !HasDateTimeShape(right))
            {
                return false;
            }

            if (!TryParse(left, out var leftDateTime) || !TryParse(right, out var rightDateTime))
            {
                return false;
            }

            comparison = leftDateTime.CompareTo(rightDateTime);
            return true;
        }

        private static bool TryParse(string text, out DateTimeOffset dateTime)
        {
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dateTime);
        }

        /// <summary>
        /// Gets whether text starts as an ISO 8601 date and time does: a date ("yyyy-MM-dd") on its own, or followed by
        /// a "T" (or a space) and at least the hours and minutes ("HH:mm"). Whether it's a valid one is left to parsing.
        /// </summary>
        private static bool HasDateTimeShape(string text)
        {
            const int DateLength = 10;
            const int DateAndHoursAndMinutesLength = 16;

            if (text.Length < DateLength ||
                !IsDigits(text, 0, 4) || text[4] != '-' ||
                !IsDigits(text, 5, 2) || text[7] != '-' ||
                !IsDigits(text, 8, 2))
            {
                return false;
            }

            if (text.Length == DateLength)
            {
                return true;
            }

            return text.Length >= DateAndHoursAndMinutesLength &&
                (text[10] == 'T' || text[10] == 't' || text[10] == ' ') &&
                IsDigits(text, 11, 2) && text[13] == ':' && IsDigits(text, 14, 2);
        }

        private static bool IsDigits(string text, int start, int count)
        {
            for (var i = start; i < start + count; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
