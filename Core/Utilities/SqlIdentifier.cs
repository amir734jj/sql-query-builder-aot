// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

/// <summary>
/// Formats SQL identifiers using standard double-quote escaping.
/// </summary>
internal static class SqlIdentifier
{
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
}
