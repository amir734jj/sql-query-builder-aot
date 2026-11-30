// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Formatting;

using System.Globalization;

/// <summary>
/// Formats precision and scale in SQL type declarations.
/// </summary>
internal static class SqlTypeName
{
    /// <summary>
    /// Formats a SQL type name with optional precision and scale.
    /// </summary>
    /// <param name="keyword">The SQL type keyword.</param>
    /// <param name="precision">The optional precision.</param>
    /// <param name="scale">The optional scale.</param>
    /// <returns>The formatted SQL type declaration.</returns>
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
