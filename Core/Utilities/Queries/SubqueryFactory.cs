// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Queries;

using SqlQueryBuilderAot.Builders.Typed.Queries;
using SqlQueryBuilderAot.Builders.Untyped.Queries;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the SubqueryFactory value.</summary>
internal static class SubqueryFactory
{
    /// <summary>
    /// Builds a snapshot of a name-based subquery.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="configure">The configure value.</param>
    /// <param name="context">The context value.</param>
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
    /// <returns>The operation result.</returns>
    /// <param name="configure">The configure value.</param>
    /// <param name="context">The context value.</param>
    /// <typeparam name="T">The t type.</typeparam>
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
    /// <returns>The operation result.</returns>
    /// <param name="query">The query value.</param>
    internal static QueryState SingleColumn(QueryState query)
    {
        if (query.Columns.Length != 1 || query.Columns[0].IsWildcard
            || (query.Unions?.Any(union => HasWildcard(union.Query)) ?? false))
        {
            throw new InvalidOperationException("The subquery must select exactly one column.");
        }

        return query;
    }

    /// <summary>
    /// Requires identifiable, unique output names for a derived table.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="query">The query value.</param>
    internal static QueryState NamedColumns(QueryState query)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in query.Columns)
        {
            if (column.IsWildcard)
            {
                throw new InvalidOperationException("Derived-table columns must have unique, identifiable names.");
            }

            var name = column.Alias ?? (column.Aggregate is null && column.Arithmetic is null && column.Subquery is null ? column.Column?.Name : null);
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
    /// <returns>The operation result.</returns>
    /// <param name="op">The op value.</param>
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
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Scalar subqueries require a comparison operator."),
        };
    }

    private static bool HasWildcard(QueryState query) =>
        query.Columns.Any(column => column.IsWildcard) || (query.Unions?.Any(union => HasWildcard(union.Query)) ?? false);
}
