// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Literals;

using System.Globalization;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Utilities.Formatting;

/// <summary>Gets or sets the SqlLiteral value.</summary>
internal static class SqlLiteral
{
    /// <summary>
    /// Quotes and escapes a SQL string literal.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="value">The value value.</param>
    internal static string Quote(string value)
    {
        return $"'{value.Replace("'", "''")}'";
    }

    /// <summary>
    /// Formats a supported scalar value as a SQL literal.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="value">The value value.</param>
    internal static string Format(object? value)
    {
        return value switch
        {
            null or DBNull => "NULL",
            string text => QuoteText(text),
            char character => QuoteText(character.ToString()),
            bool boolean => boolean ? "1" : "0",
            byte[] bytes => $"X'{HexEncoding.Encode(bytes)}'",
            Guid guid => Quote(guid.ToString("D")),
            IFormattable date when PlatformScalarTypes.IsDateOnly(value.GetType()) =>
                Quote(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            IFormattable time when PlatformScalarTypes.IsTimeOnly(value.GetType()) =>
                Quote(time.ToString("O", CultureInfo.InvariantCulture)),
            DateTime date => Quote(date.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture)),
            DateTimeOffset date => Quote(date.ToString("O", CultureInfo.InvariantCulture)),
            TimeSpan time => Quote(time.ToString("c", CultureInfo.InvariantCulture)),
            Enum enumeration => enumeration.ToString("D"),
            float number when float.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
            double number when double.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
            IFormattable number when PlatformScalarTypes.IsHalf(value.GetType()) =>
                PlatformScalarTypes.FormatHalf(number),
            IFormattable number when value is sbyte or byte or short or ushort or int or uint or long or ulong
                    or decimal =>
                number.ToString(null, CultureInfo.InvariantCulture),
            _ => throw new NotSupportedException(
                $"Values of type '{value.GetType().Name}' are not supported as SQL defaults."),
        };
    }

    /// <summary>
    /// Formats a text value as a SQL literal, rejecting unsupported characters.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="value">The value value.</param>
    internal static string QuoteText(string value)
    {
        if (value.Contains('\0'))
        {
            throw new ArgumentException("SQL string defaults cannot contain a NUL character.", nameof(value));
        }

        return Quote(value);
    }
}
