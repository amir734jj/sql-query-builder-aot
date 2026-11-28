using System.Linq.Expressions;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Builds a SELECT over a typed projection, using a subquery for the original selection.
/// </summary>
/// <example><c>SELECT "projection"."Name" FROM (SELECT "Name" AS "Name" FROM "Users") AS "projection"</c></example>
public interface IProjectedSelectQueryBuilder<T>
{
    /// <summary>
    /// Selects projected properties for the outer query.
    /// </summary>
    IProjectedSelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Adds a projected-property condition, combined with preceding conditions using AND.
    /// </summary>
    IProjectedSelectQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a projected-property condition using AND.
    /// </summary>
    IProjectedSelectQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a projected-property condition using OR.
    /// </summary>
    IProjectedSelectQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds an ordering on a projected property, for example <c>ORDER BY "projection"."Name" ASC</c>.
    /// </summary>
    IProjectedSelectQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> property,
        SortDirection direction = SortDirection.Ascending);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}
