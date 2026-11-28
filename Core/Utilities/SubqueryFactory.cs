using SqlQueryBuilderAot.Builders;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.States;

namespace SqlQueryBuilderAot.Utilities;

internal static class SubqueryFactory
{
    /// <summary>
    /// Builds a snapshot of a name-based subquery.
    /// </summary>
    internal static QueryState Create(Action<ISelectQueryBuilder> configure, QueryBuilderContext context)
    {
        Guard.NotNull(configure);
        var builder = new StringSelectQueryBuilder(context);
        configure(builder);
        return builder.Snapshot();
    }

    /// <summary>
    /// Builds a snapshot of a typed subquery.
    /// </summary>
    internal static QueryState Create<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        Action<ISelectQueryBuilder<T>> configure, QueryBuilderContext context)
    {
        Guard.NotNull(configure);
        var builder = new TypedSelectQueryBuilder<T>(context);
        configure(builder);
        return builder.SnapshotQuery();
    }

    /// <summary>
    /// Requires a single output column for scalar and IN subqueries.
    /// </summary>
    internal static QueryState SingleColumn(QueryState query)
    {
        if (query.Columns.Length != 1)
        {
            throw new InvalidOperationException("The subquery must select exactly one column.");
        }

        return query;
    }

    /// <summary>
    /// Requires identifiable, unique output names for a derived table.
    /// </summary>
    internal static QueryState NamedColumns(QueryState query)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in query.Columns)
        {
            var name = column.Alias ?? (column.Aggregate is null && column.Arithmetic is null && column.Subquery is null
                ? column.Column?.Name : null);
            if (string.IsNullOrWhiteSpace(name) || !names.Add(name))
            {
                throw new InvalidOperationException("Derived-table columns must have unique, identifiable names.");
            }
        }

        return query;
    }

    /// <summary>
    /// Resolves a supported scalar subquery comparison operator.
    /// </summary>
    internal static string Comparison(WhereOperator op)
    {
        return op switch
        {
            WhereOperator.Equal => "=",
            WhereOperator.NotEqual => "<>",
            WhereOperator.GreaterThan => ">",
            WhereOperator.GreaterThanOrEqual => ">=",
            WhereOperator.LessThan => "<",
            WhereOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Scalar subqueries require a comparison operator.")
        };
    }
}
