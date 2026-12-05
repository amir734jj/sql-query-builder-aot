// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using System.Globalization;

/// <summary>Recognizes the JSON path subset used by runtime validation and compiler diagnostics.</summary>
internal static class JsonPathGrammar
{
    /// <summary>Reads ASCII property names and non-negative Int32 array indexes.</summary>
    /// <param name="path">The path to validate.</param>
    /// <param name="segments">The parsed segments on success.</param>
    /// <returns>Whether the complete path is valid.</returns>
    internal static bool TryParse(string? path, out string[] segments)
    {
        segments = [];
        if (path is null || path.Length == 0 || path[0] != '$')
        {
            return false;
        }

        var result = new List<string>();
        var position = 1;
        while (position < path.Length)
        {
            var kind = path[position++];
            var start = position;
            if (kind == '.')
            {
                if (position == path.Length || !IsPropertyStart(path[position]))
                {
                    return false;
                }

                while (position < path.Length && (IsPropertyStart(path[position]) || IsDigit(path[position])))
                {
                    position++;
                }
            }
            else if (kind == '[')
            {
                while (position < path.Length && IsDigit(path[position]))
                {
                    position++;
                }

                var length = position - start;
                if (length == 0 || position == path.Length || path[position] != ']'
                    || (length > 1 && path[start] == '0')
                    || !int.TryParse(path.Substring(start, length), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            result.Add(path.Substring(start, position - start));
            if (kind == '[')
            {
                position++;
            }
        }

        segments = result.ToArray();
        return true;
    }

    private static bool IsPropertyStart(char value) => value is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_';

    private static bool IsDigit(char value) => value is >= '0' and <= '9';
}
