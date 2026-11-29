// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using System.Globalization;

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
        if (path[0] != '$')
        {
            throw InvalidPath();
        }

        var segments = new List<string>();
        var position = 1;
        while (position < path.Length)
        {
            switch (path[position])
            {
                case '.':
                    segments.Add(ParseProperty(path, ref position));
                    break;
                case '[':
                    segments.Add(ParseIndex(path, ref position));
                    break;
                default:
                    throw InvalidPath();
            }
        }

        return segments.ToArray();
    }

    private static string ParseProperty(string path, ref int position)
    {
        var start = ++position;
        if (position == path.Length || !IsPropertyStart(path[position]))
        {
            throw InvalidPath();
        }

        while (position < path.Length && (IsPropertyStart(path[position]) || IsDigit(path[position])))
        {
            position++;
        }

        return path.Substring(start, position - start);
    }

    private static string ParseIndex(string path, ref int position)
    {
        var start = ++position;
        while (position < path.Length && IsDigit(path[position]))
        {
            position++;
        }

        var length = position - start;
        if (length == 0 || position == path.Length || path[position] != ']'
            || (length > 1 && path[start] == '0')
            || !int.TryParse(path.Substring(start, length), NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw InvalidPath();
        }

        position++;
        return path.Substring(start, length);
    }

    private static bool IsPropertyStart(char value) => value is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_';

    private static bool IsDigit(char value) => value is >= '0' and <= '9';

    private static ArgumentException InvalidPath() =>
        new("JSON paths must start with $ and use .property names (ASCII letters, digits, underscores; no leading digit) or [non-negative Int32 indexes without leading zeros].", "path");
}
