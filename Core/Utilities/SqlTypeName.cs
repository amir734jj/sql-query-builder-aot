using System.Globalization;

namespace SqlQueryBuilderAot.Utilities;

internal static class SqlTypeName
{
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
