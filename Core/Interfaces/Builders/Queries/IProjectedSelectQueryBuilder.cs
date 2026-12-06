// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>
/// Builds a SELECT over a typed projection, using a subquery for the original selection.
/// </summary>
/// <example><c>SELECT "projection"."Name" FROM (SELECT "Name" AS "Name" FROM "Users") AS "projection"</c>.</example>
/// <typeparam name="T">The type of the projected row.</typeparam>
public interface IProjectedSelectQueryBuilder<T> : IQueryPlanBuilder
{
    /// <summary>
    /// Selects projected properties for the outer query.
    /// </summary>
    /// <param name="properties">The projected properties to select.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);

    /// <summary>Adds a caller-supplied SQL expression to the outer SELECT list.</summary>
    /// <param name="sql">The raw SQL expression with zero-based placeholders.</param>
    /// <param name="alias">The optional output alias.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> SelectRaw(string sql, string? alias = null, params object?[] parameters);

    /// <summary>Adds a projected predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Where(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a projected predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a projected predicate using OR.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a caller-supplied SQL predicate using AND.</summary>
    /// <param name="sql">The raw SQL predicate with zero-based placeholders.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> WhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a caller-supplied SQL predicate using AND.</summary>
    /// <param name="sql">The raw SQL predicate with zero-based placeholders.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> AndWhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a caller-supplied SQL predicate using OR.</summary>
    /// <param name="sql">The raw SQL predicate with zero-based placeholders.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> OrWhereRaw(string sql, params object?[] parameters);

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
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> property);

    /// <summary>
    /// Adds a descending ordering on a projected property.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the projected property to order by.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> OrderByDescending<TValue>(Expression<Func<T, TValue>> property);

    /// <summary>Sets the maximum number of returned projected rows. Can only be specified once per query.</summary>
    /// <param name="count">A non-negative row count.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Limit(int count);

    /// <summary>Sets the number of projected rows to skip. Can only be specified once per query. Requires a limit before building.</summary>
    /// <param name="count">A non-negative row count.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Offset(int count);

    /// <summary>Adds a name-based SELECT branch with duplicate rows removed from the combined results.</summary>
    /// <param name="configure">Configures a branch with the same number of columns as this projection.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> Union(Action<ISelectQueryBuilder> configure);

    /// <summary>Adds a name-based SELECT branch while preserving duplicate rows.</summary>
    /// <param name="configure">Configures a branch with the same number of columns as this projection.</param>
    /// <returns>The projected query builder.</returns>
    IProjectedSelectQueryBuilder<T> UnionAll(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}
