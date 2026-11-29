// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

/// <summary>
/// Starts an UPDATE statement by selecting its table.
/// </summary>
/// <example><c>UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1</c>.</example>
public interface IUpdateQueryBuilder
{
    /// <summary>
    /// Specifies the table to update.
    /// </summary>
    /// <param name="table">The table to update.</param>
    /// <returns>A builder for specifying the first assignment.</returns>
    IUpdateSetQueryBuilder Table(string table);
}

/// <summary>
/// Requires the first assignment for an UPDATE statement.
/// </summary>
public interface IUpdateSetQueryBuilder
{
    /// <summary>
    /// Assigns a parameterized value to a column, for example <c>SET "Name" = @p0</c>.
    /// </summary>
    /// <param name="column">The column to update.</param>
    /// <param name="value">The value to assign.</param>
    /// <returns>A builder for additional assignments or a filter.</returns>
    IUpdateAssignmentsQueryBuilder Set(string column, object? value);
}

/// <summary>
/// Allows additional UPDATE assignments or a row filter.
/// </summary>
public interface IUpdateAssignmentsQueryBuilder : IUpdateFilterQueryBuilder
{
    /// <summary>
    /// Adds another parameterized column assignment.
    /// </summary>
    /// <param name="column">The column to update.</param>
    /// <param name="value">The value to assign.</param>
    /// <returns>A builder for additional assignments or a filter.</returns>
    IUpdateAssignmentsQueryBuilder Set(string column, object? value);
}

/// <summary>
/// Specifies which rows an UPDATE may affect.
/// </summary>
public interface IUpdateFilterQueryBuilder
{
    /// <summary>
    /// Adds a condition using AND, for example <c>WHERE "Id" = @p1</c>.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IUpdateReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a condition using AND.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IUpdateReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a condition using OR.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IUpdateReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IUpdateReadyQueryBuilder Where(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IUpdateReadyQueryBuilder AndWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IUpdateReadyQueryBuilder OrWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Explicitly permits an UPDATE without a WHERE clause.
    /// </summary>
    /// <returns>A builder that permits updating all rows.</returns>
    IUpdateReadyQueryBuilder AllowAllRows();
}

/// <summary>
/// Builds an UPDATE after a filter or explicit all-rows permission.
/// </summary>
public interface IUpdateReadyQueryBuilder : IUpdateFilterQueryBuilder
{
    /// <summary>Appends columns to return from updated rows on a supported dialect.</summary>
    /// <param name="columns">The mapped column names to return.</param>
    /// <returns>The current query builder.</returns>
    IUpdateReadyQueryBuilder Returning(params string[] columns);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Starts an UPDATE for the table mapped to <typeparamref name="T"/>.
/// </summary>
/// <example>
/// <code>
/// var update = queries.CreateUpdate&lt;User&gt;()
///     .Set(user =&gt; user.Name, "Ada")
///     .Where(user =&gt; user.Id, WhereOperator.Equal, 1)
///     .Build();
/// // UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1
/// </code>
/// </example>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Assigns a parameterized value to the selected property.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to update.</param>
    /// <param name="value">The value to assign.</param>
    /// <returns>A builder for additional assignments or a filter.</returns>
    IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
}

/// <summary>
/// Allows additional typed UPDATE assignments or a row filter.
/// </summary>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IUpdateAssignmentsQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateFilterQueryBuilder<T>
{
    /// <summary>
    /// Adds another parameterized property assignment.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to update.</param>
    /// <param name="value">The value to assign.</param>
    /// <returns>A builder for additional assignments or a filter.</returns>
    IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
}

/// <summary>
/// Specifies which rows a typed UPDATE may affect.
/// </summary>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IUpdateFilterQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds a property condition using AND, for example <c>WHERE "Id" = @p1</c>.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IUpdateReadyQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a property condition using AND.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IUpdateReadyQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a property condition using OR.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IUpdateReadyQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IUpdateReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IUpdateReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IUpdateReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Explicitly permits an UPDATE without a WHERE clause.
    /// </summary>
    /// <returns>A builder that permits updating all rows.</returns>
    IUpdateReadyQueryBuilder<T> AllowAllRows();
}

/// <summary>
/// Builds a typed UPDATE after a filter or explicit all-rows permission.
/// </summary>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IUpdateReadyQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateFilterQueryBuilder<T>
{
    /// <summary>Appends properties to return from updated rows on a supported dialect.</summary>
    /// <param name="properties">Direct mapped properties to return.</param>
    /// <returns>The current query builder.</returns>
    IUpdateReadyQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}
