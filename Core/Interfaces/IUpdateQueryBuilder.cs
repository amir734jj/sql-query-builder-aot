using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Starts an UPDATE statement by selecting its table.
/// </summary>
/// <example><c>UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1</c></example>
public interface IUpdateQueryBuilder
{
    /// <summary>
    /// Specifies the table to update.
    /// </summary>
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
    IUpdateReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a condition using AND.
    /// </summary>
    IUpdateReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a condition using OR.
    /// </summary>
    IUpdateReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IUpdateReadyQueryBuilder Where(Action<IWhereGroup> configure);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IUpdateReadyQueryBuilder AndWhere(Action<IWhereGroup> configure);
    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    IUpdateReadyQueryBuilder OrWhere(Action<IWhereGroup> configure);
    /// <summary>
    /// Explicitly permits an UPDATE without a WHERE clause.
    /// </summary>
    IUpdateReadyQueryBuilder AllowAllRows();
}

/// <summary>
/// Builds an UPDATE after a filter or explicit all-rows permission.
/// </summary>
public interface IUpdateReadyQueryBuilder : IUpdateFilterQueryBuilder
{
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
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
public interface IUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Assigns a parameterized value to the selected property.
    /// </summary>
    IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
}

/// <summary>
/// Allows additional typed UPDATE assignments or a row filter.
/// </summary>
public interface IUpdateAssignmentsQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateFilterQueryBuilder<T>
{
    /// <summary>
    /// Adds another parameterized property assignment.
    /// </summary>
    IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
}

/// <summary>
/// Specifies which rows a typed UPDATE may affect.
/// </summary>
public interface IUpdateFilterQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds a property condition using AND, for example <c>WHERE "Id" = @p1</c>.
    /// </summary>
    IUpdateReadyQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a property condition using AND.
    /// </summary>
    IUpdateReadyQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a property condition using OR.
    /// </summary>
    IUpdateReadyQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IUpdateReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);
    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    IUpdateReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);
    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    IUpdateReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);
    /// <summary>
    /// Explicitly permits an UPDATE without a WHERE clause.
    /// </summary>
    IUpdateReadyQueryBuilder<T> AllowAllRows();
}

/// <summary>
/// Builds a typed UPDATE after a filter or explicit all-rows permission.
/// </summary>
public interface IUpdateReadyQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateFilterQueryBuilder<T>
{
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}
