// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Formatting;

using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>
/// Formats SQL identifiers using standard double-quote escaping.
/// </summary>
internal static class SqlIdentifier
{
    /// <summary>Gets the SQLite identifier comparer.</summary>
    internal static readonly IEqualityComparer<string?> SqliteComparer = new SqliteColumnComparer();

    /// <summary>Gets the equality comparer for quoted column names in a dialect.</summary>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The column-name comparer.</returns>
    internal static IEqualityComparer<string?> ColumnComparer(ISqlDialect dialect)
    {
        return (dialect as IDialectCapabilities)?.IdentifierComparer ?? StringComparer.Ordinal;
    }

    /// <summary>
    /// Quotes and escapes a SQL identifier with double quotes.
    /// </summary>
    /// <param name="identifier">The identifier to quote.</param>
    /// <returns>The quoted and escaped identifier.</returns>
    internal static string Quote(string identifier)
    {
        Guard.NotNullOrWhiteSpace(identifier);
        return $"\"{identifier.Replace("\"", "\"\"")}\"";
    }

    private sealed class SqliteColumnComparer : IEqualityComparer<string?>
    {
        public bool Equals(string? x, string? y) => AsciiIdentifier.Equals(x, y);

        public int GetHashCode(string? obj)
        {
            Guard.NotNull(obj);
            HashCode hash = default;
            foreach (var character in obj)
            {
                hash.Add(AsciiIdentifier.Fold(character));
            }

            return hash.ToHashCode();
        }
    }
}
