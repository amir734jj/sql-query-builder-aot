namespace SqlQueryBuilderAot.Utilities;

internal static class SqlIdentifier
{
    /// <summary>
    /// Quotes and escapes a SQL identifier with double quotes.
    /// </summary>
    internal static string Quote(string identifier)
    {
        Guard.NotNullOrWhiteSpace(identifier);
        return $"\"{identifier.Replace("\"", "\"\"")}\"";
    }
}
