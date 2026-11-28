using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Builds a parenthesized group of conditions using column names.
/// </summary>
/// <example><c>("Name" = @p0 OR "Name" = @p1)</c></example>
public interface IWhereGroup
{
    /// <summary>
    /// Compares a column with a single-column scalar subquery; <paramref name="or"/> combines using OR.
    /// </summary>
    IWhereGroup WhereSubquery(string column, WhereOperator @operator, Action<ISelectQueryBuilder> configure, bool or = false);

    /// <summary>
    /// Tests membership in a single-column subquery; <paramref name="negated"/> selects NOT IN and <paramref name="or"/> combines using OR.
    /// </summary>
    IWhereGroup WhereInSubquery(string column, Action<ISelectQueryBuilder> configure, bool negated = false, bool or = false);

    /// <summary>
    /// Compares two columns using AND, for example <c>"t0"."Id" = "t1"."UserId"</c>.
    /// </summary>
    IWhereGroup WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null);

    /// <summary>
    /// Adds an EXISTS subquery condition using AND.
    /// </summary>
    IWhereGroup WhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds an EXISTS subquery condition using OR.
    /// </summary>
    IWhereGroup OrWhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using AND.
    /// </summary>
    IWhereGroup WhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using OR.
    /// </summary>
    IWhereGroup OrWhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a parameterized column condition using AND.
    /// </summary>
    IWhereGroup Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using AND.
    /// </summary>
    IWhereGroup AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using OR.
    /// </summary>
    IWhereGroup OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    IWhereGroup Where(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    IWhereGroup AndWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a nested parenthesized group using OR.
    /// </summary>
    IWhereGroup OrWhere(Action<IWhereGroup> configure);
}

/// <summary>
/// Builds a parenthesized group of conditions using mapped properties.
/// </summary>
/// <example><c>("Name" = @p0 OR "Name" = @p1)</c></example>
public interface IWhereGroup<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Compares a property with a single-column scalar subquery; <paramref name="on"/> optionally correlates it and <paramref name="or"/> combines using OR.
    /// </summary>
    IWhereGroup<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Expression<Func<T, object?>> property, WhereOperator @operator, Action<ISelectQueryBuilder<TInner>> configure,
        Expression<Func<T, TInner, bool>>? on = null, bool or = false);

    /// <summary>
    /// Tests membership in a single-column subquery; <paramref name="negated"/> selects NOT IN,
    /// <paramref name="on"/> optionally correlates it, and <paramref name="or"/> combines using OR.
    /// </summary>
    IWhereGroup<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Expression<Func<T, object?>> property, Action<ISelectQueryBuilder<TInner>> configure,
        Expression<Func<T, TInner, bool>>? on = null, bool negated = false, bool or = false);

    /// <summary>
    /// Adds an EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    IWhereGroup<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds an EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    IWhereGroup<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    IWhereGroup<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    IWhereGroup<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a parameterized property condition using AND.
    /// </summary>
    IWhereGroup<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined property using AND.
    /// </summary>
    IWhereGroup<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized property condition using AND.
    /// </summary>
    IWhereGroup<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined property using AND.
    /// </summary>
    IWhereGroup<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized property condition using OR.
    /// </summary>
    IWhereGroup<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined property using OR.
    /// </summary>
    IWhereGroup<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    IWhereGroup<T> Where(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    IWhereGroup<T> AndWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a nested parenthesized group using OR.
    /// </summary>
    IWhereGroup<T> OrWhere(Action<IWhereGroup<T>> configure);
}
