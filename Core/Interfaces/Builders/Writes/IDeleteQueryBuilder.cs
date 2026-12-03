// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>
/// Starts a DELETE statement by selecting its table.
/// </summary>
/// <example><c>DELETE FROM "Users" WHERE "Id" = @p0</c>.</example>
public interface IDeleteQueryBuilder
{
    /// <summary>
    /// Specifies the table to delete rows from once per statement.
    /// </summary>
    /// <param name="table">The table from which rows will be deleted.</param>
    /// <returns>A builder for specifying the rows to delete.</returns>
    IDeleteFilterQueryBuilder From(string table);
}

/// <summary>
/// Specifies which rows a DELETE may affect.
/// </summary>
public interface IDeleteFilterQueryBuilder
{
    /// <summary>Filters rows by extracted JSON text.</summary>
    /// <param name="column">The JSON column.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <returns>The filtered delete builder.</returns>
    IDeleteReadyQueryBuilder WhereJsonText(
        string column, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false);

    /// <summary>
    /// Adds a condition using AND, for example <c>WHERE "Id" = @p0</c>.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a condition using AND.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a condition using OR.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IDeleteReadyQueryBuilder Where(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IDeleteReadyQueryBuilder AndWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IDeleteReadyQueryBuilder OrWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Explicitly permits a DELETE without a WHERE clause.
    /// </summary>
    /// <returns>A builder that permits deleting all rows.</returns>
    IDeleteReadyQueryBuilder AllowAllRows();
}

/// <summary>
/// Builds a DELETE after a filter or explicit all-rows permission.
/// </summary>
public interface IDeleteReadyQueryBuilder : IQueryPlanBuilder, IDeleteFilterQueryBuilder
{
    /// <summary>Appends columns to return from deleted rows on a supported dialect.</summary>
    /// <param name="columns">The mapped column names to return.</param>
    /// <returns>The current query builder.</returns>
    IDeleteReadyQueryBuilder Returning(params string[] columns);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Starts a DELETE for the table mapped to <typeparamref name="T"/>.
/// </summary>
/// <example><c>DELETE FROM "Users" WHERE "Id" = @p0</c>.</example>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IDeleteFilterQueryBuilder<T>
{
}

/// <summary>
/// Specifies which rows a typed DELETE may affect.
/// </summary>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IDeleteFilterQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Filters rows by extracted JSON text from a mapped property.</summary>
    /// <param name="property">The JSON property.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <returns>The filtered delete builder.</returns>
    IDeleteReadyQueryBuilder<T> WhereJsonText(
        Expression<Func<T, object?>> property,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false);

    /// <summary>Adds a predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder<T> Where(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a predicate using OR.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a property condition using AND.</summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>A builder with the added condition.</returns>
    IDeleteReadyQueryBuilder<T> Where<TValue>(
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
    IDeleteReadyQueryBuilder<T> AndWhere<TValue>(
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
    IDeleteReadyQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IDeleteReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IDeleteReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    /// <param name="configure">Configures the grouped conditions.</param>
    /// <returns>A builder with the added condition group.</returns>
    IDeleteReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Explicitly permits a DELETE without a WHERE clause.
    /// </summary>
    /// <returns>A builder that permits deleting all rows.</returns>
    IDeleteReadyQueryBuilder<T> AllowAllRows();
}

/// <summary>
/// Builds a typed DELETE after a filter or explicit all-rows permission.
/// </summary>
/// <typeparam name="T">The model mapped to the table.</typeparam>
public interface IDeleteReadyQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder, IDeleteFilterQueryBuilder<T>
{
    /// <summary>Appends properties to return from deleted rows on a supported dialect.</summary>
    /// <param name="properties">Direct mapped properties to return.</param>
    /// <returns>The current query builder.</returns>
    IDeleteReadyQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}
