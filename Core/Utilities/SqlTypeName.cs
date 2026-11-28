using System.Globalization;

namespace SqlQueryBuilderAot.Utilities;

internal static class SqlTypeName
{
    /// <summary>
    /// Formats a SQL type name with optional precision and scale.
    /// </summary>
    internal static string WithPrecision(string keyword, int? precision, int? scale)
    {
        if (precision is not { } digits)
        {
            return keyword;
        }

        return scale is { } decimals
            ? $"{keyword}({digits.ToString(CultureInfo.InvariantCulture)}, {decimals.ToString(CultureInfo.InvariantCulture)})"
            : $"{keyword}({digits.ToString(CultureInfo.InvariantCulture)})";
    }
}
