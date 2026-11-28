// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Enums;

/// <summary>
/// Builds a SELECT over a typed projection, using a subquery for the original selection.
/// </summary>
/// <example><c>SELECT "projection"."Name" FROM (SELECT "Name" AS "Name" FROM "Users") AS "projection"</c>.</example>
/// <typeparam name="T">The type of the projected row.</typeparam>
public interface IProjectedSelectQueryBuilder<T>
{
    /// <summary>
    /// Selects projected properties for the outer query.
    /// </summary>
    /// <param name="properties">The projected properties to select.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Adds a projected-property condition, combined with preceding conditions using AND.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the projected property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a projected-property condition using AND.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the projected property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a projected-property condition using OR.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the projected property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds an ordering on a projected property, for example <c>ORDER BY "projection"."Name" ASC</c>.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the projected property to order by.</param>
    /// <param name="direction">The sort direction.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> OrderBy<TValue>(
        Expression<Func<T, TValue>> property,
        SortDirection direction = SortDirection.Ascending);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}
