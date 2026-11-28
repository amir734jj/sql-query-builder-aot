using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models;

namespace SqlQueryBuilderAot.Utilities;

internal static class AggregateExpression
{
    /// <summary>
    /// Creates a validated aggregate expression with an optional alias.
    /// </summary>
    internal static SqlExpression Create(AggregateFunction function, ColumnReference? column, string? alias = null)
    {
        _ = Keyword(function);
        if (column is null && function != AggregateFunction.Count)
        {
            throw new ArgumentException("Only COUNT can omit a column.", nameof(column));
        }

        if (column is not null)
        {
            Guard.NotNullOrWhiteSpace(column.Name);
        }

        if (alias is not null)
        {
            Guard.NotNullOrWhiteSpace(alias);
        }

        return new SqlExpression(column, function, alias);
    }

    /// <summary>
    /// Returns the SQL keyword for an aggregate function.
    /// </summary>
    internal static string Keyword(AggregateFunction function)
    {
        return function switch
        {
            AggregateFunction.Count => "COUNT",
            AggregateFunction.Sum => "SUM",
            AggregateFunction.Average => "AVG",
            AggregateFunction.Min => "MIN",
            AggregateFunction.Max => "MAX",
            _ => throw new ArgumentOutOfRangeException(nameof(function), function, "Unknown aggregate function.")
        };
    }
}
