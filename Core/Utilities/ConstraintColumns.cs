// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

/// <summary>Validates and snapshots constraint column lists.</summary>
internal static class ConstraintColumns
{
    /// <summary>Requires nonempty, distinct column names.</summary>
    /// <param name="columns">The supplied column names.</param>
    /// <returns>A validated copy.</returns>
    internal static string[] Validate(string[] columns)
    {
        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one constraint column is required.", nameof(columns));
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
            if (!names.Add(column))
            {
                throw new ArgumentException("Duplicate constraint columns are not supported.", nameof(columns));
            }
        }

        return columns.ToArray();
    }
}
