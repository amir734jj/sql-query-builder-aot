namespace SqlQueryBuilderAot.Utilities;

internal static class SqlIdentifier
{
    internal static string Quote(string identifier)
    {
        Guard.NotNullOrWhiteSpace(identifier);
        return $"\"{identifier.Replace("\"", "\"\"")}\"";
    }
}
