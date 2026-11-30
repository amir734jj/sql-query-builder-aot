// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Json;

using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Parses the portable property and array-index subset of JSON paths.</summary>
internal static class JsonPath
{
    // Keep this grammar narrower than full JSONPath so every accepted path can be rendered by each SQL dialect.

    /// <summary>Validates a path and returns its property names and array indexes.</summary>
    /// <param name="path">A path starting with $, followed by .property or [index] segments.</param>
    /// <returns>The ordered path segments.</returns>
    internal static string[] Parse(string path)
    {
        Guard.NotNullOrWhiteSpace(path);
        if (!JsonPathGrammar.TryParse(path, out var segments))
        {
            throw InvalidPath();
        }

        return segments;
    }

    private static ArgumentException InvalidPath() =>
        new("JSON paths must start with $ and use .property names (ASCII letters, digits, underscores; no leading digit) or [non-negative Int32 indexes without leading zeros].", "path");
}
