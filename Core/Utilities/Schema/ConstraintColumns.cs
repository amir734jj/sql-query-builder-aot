// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Schema;

using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Validates and snapshots constraint column lists.</summary>
internal static class ConstraintColumns
{
    /// <summary>Requires nonempty, distinct column names.</summary>
    /// <param name="columns">The supplied column names.</param>
    /// <param name="comparer">The optional dialect-specific column comparer.</param>
    /// <returns>A validated copy.</returns>
    internal static string[] Validate(string[] columns, IEqualityComparer<string?>? comparer = null)
    {
        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one constraint column is required.", nameof(columns));
        }

        var names = new HashSet<string>(comparer ?? StringComparer.OrdinalIgnoreCase);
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
