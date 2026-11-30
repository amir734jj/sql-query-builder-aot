// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Queries;

using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Validates and appends a RETURNING column list atomically.</summary>
internal static class ReturningColumns
{
    /// <summary>Appends non-empty, unique column names without partially modifying the target.</summary>
    /// <param name="target">Previously selected returning columns.</param>
    /// <param name="columns">Additional returning columns.</param>
    internal static void Add(List<string> target, string[] columns)
    {
        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one returning column is required.", nameof(columns));
        }

        var names = new HashSet<string>(target, StringComparer.Ordinal);
        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
            if (!names.Add(column))
            {
                throw new ArgumentException("Duplicate returning columns are not supported.", nameof(columns));
            }
        }

        target.AddRange(columns);
    }
}
