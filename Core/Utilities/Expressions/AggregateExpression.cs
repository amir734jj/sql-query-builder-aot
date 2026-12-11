// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the AggregateExpression value.</summary>
internal static class AggregateExpression
{
    /// <summary>
    /// Creates a validated aggregate expression with an optional alias.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="function">The function value.</param>
    /// <param name="column">The column value.</param>
    /// <param name="alias">The alias value.</param>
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
    /// <returns>The operation result.</returns>
    /// <param name="function">The function value.</param>
    internal static string Keyword(AggregateFunction function)
    {
        return function switch
        {
            AggregateFunction.Count or AggregateFunction.CountDistinct => "COUNT",
            AggregateFunction.Sum => "SUM",
            AggregateFunction.Average => "AVG",
            AggregateFunction.Min => "MIN",
            AggregateFunction.Max => "MAX",
            _ => throw new ArgumentOutOfRangeException(nameof(function), function, "Unknown aggregate function."),
        };
    }

    /// <summary>Formats an aggregate and its rendered argument as SQL.</summary>
    /// <param name="function">The aggregate function.</param>
    /// <param name="column">The rendered aggregate argument.</param>
    /// <returns>The formatted SQL aggregate expression.</returns>
    internal static string Format(AggregateFunction function, string column)
    {
        var argument = function == AggregateFunction.CountDistinct ? $"DISTINCT {column}" : column;
        return $"{Keyword(function)}({argument})";
    }
}
