using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Starts a DELETE statement by selecting its table.
/// </summary>
/// <example><c>DELETE FROM "Users" WHERE "Id" = @p0</c></example>
public interface IDeleteQueryBuilder
{
    /// <summary>
    /// Specifies the table to delete rows from.
    /// </summary>
    IDeleteFilterQueryBuilder From(string table);
}

/// <summary>
/// Specifies which rows a DELETE may affect.
/// </summary>
public interface IDeleteFilterQueryBuilder
{
    /// <summary>
    /// Adds a condition using AND, for example <c>WHERE "Id" = @p0</c>.
    /// </summary>
    IDeleteReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a condition using AND.
    /// </summary>
    IDeleteReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a condition using OR.
    /// </summary>
    IDeleteReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IDeleteReadyQueryBuilder Where(Action<IWhereGroup> configure);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IDeleteReadyQueryBuilder AndWhere(Action<IWhereGroup> configure);
    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    IDeleteReadyQueryBuilder OrWhere(Action<IWhereGroup> configure);
    /// <summary>
    /// Explicitly permits a DELETE without a WHERE clause.
    /// </summary>
    IDeleteReadyQueryBuilder AllowAllRows();
}

/// <summary>
/// Builds a DELETE after a filter or explicit all-rows permission.
/// </summary>
public interface IDeleteReadyQueryBuilder : IDeleteFilterQueryBuilder
{
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Starts a DELETE for the table mapped to <typeparamref name="T"/>.
/// </summary>
/// <example><c>DELETE FROM "Users" WHERE "Id" = @p0</c></example>
public interface IDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IDeleteFilterQueryBuilder<T>
{
}

/// <summary>
/// Specifies which rows a typed DELETE may affect.
/// </summary>
public interface IDeleteFilterQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds a property condition using AND, for example <c>WHERE "Id" = @p0</c>.
    /// </summary>
    IDeleteReadyQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a property condition using AND.
    /// </summary>
    IDeleteReadyQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a property condition using OR.
    /// </summary>
    IDeleteReadyQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IDeleteReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IDeleteReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);
    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    IDeleteReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);
    /// <summary>
    /// Explicitly permits a DELETE without a WHERE clause.
    /// </summary>
    IDeleteReadyQueryBuilder<T> AllowAllRows();
}

/// <summary>
/// Builds a typed DELETE after a filter or explicit all-rows permission.
/// </summary>
public interface IDeleteReadyQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IDeleteFilterQueryBuilder<T>
{
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}
