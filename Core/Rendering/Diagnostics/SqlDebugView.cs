// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Diagnostics;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.Rendering.Literals;
using SqlQueryBuilderAot.Utilities.Formatting;

/// <summary>Gets or sets the SqlDebugView value.</summary>
internal static class SqlDebugView
{
    /// <summary>
    /// Optionally replaces parameter placeholders at their recorded offsets and indents the SQL.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="formatted">Whether to indent the preview as multiline SQL.</param>
    /// <param name="inlineParameters">Whether to substitute parameter values.</param>
    internal static string Format(string sql, IReadOnlyList<QueryParameter> parameters, bool formatted, bool inlineParameters)
    {
        if (!inlineParameters || parameters.Count == 0)
        {
            return formatted ? SqlPrettyPrinter.Format(sql) : sql;
        }

        var preview = new StringBuilder();
        var offset = 0;
        foreach (var parameter in parameters)
        {
            preview.Append(sql, offset, parameter.SqlOffset - offset);
            preview.Append(FormatValue(parameter.Value));
            offset = parameter.SqlOffset + parameter.Name.Length;
        }

        var result = preview.Append(sql, offset, sql.Length - offset).ToString();
        return formatted ? SqlPrettyPrinter.Format(result) : result;
    }

    /// <summary>
    /// Formats a parameter value for a diagnostic SQL preview.
    /// </summary>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    private static string FormatValue(object value)
    {
        return value switch
        {
            null or DBNull => "NULL",
            string text => Quote(text),
            char character => Quote(character.ToString()),
            bool boolean => boolean ? "1" : "0",
            byte[] bytes => $"X'{HexEncoding.Encode(bytes)}'",
            Guid guid => Quote(guid.ToString("D")),
            DateTime date => Quote(date.ToString("O", CultureInfo.InvariantCulture)),
            DateTimeOffset date => Quote(date.ToString("O", CultureInfo.InvariantCulture)),
            IFormattable date when PlatformScalarTypes.IsDateOnly(value.GetType()) =>
                Quote(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            IFormattable time when PlatformScalarTypes.IsTimeOnly(value.GetType()) =>
                Quote(time.ToString("O", CultureInfo.InvariantCulture)),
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
                $"Values of type {value.GetType().Name} are not supported in SQL debug previews."),
        };
    }

    /// <summary>
    /// Quotes a string for a diagnostic SQL preview.
    /// </summary>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    private static string Quote(string value)
    {
        return SqlLiteral.Quote(value);
    }
}
