// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;

/// <summary>
/// Builds a parenthesized group of conditions using column names.
/// </summary>
/// <example><c>("Name" = @p0 OR "Name" = @p1)</c>.</example>
public interface IWhereGroup
{
    /// <summary>Adds a JSON text comparison to the condition group.</summary>
    /// <param name="column">The JSON column.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <param name="sourceAlias">An optional source or joined table alias.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup WhereJsonText(
        string column,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false,
        string? sourceAlias = null);

    /// <summary>
    /// Compares a column with a single-column scalar subquery; <paramref name="or"/> combines using OR.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="configure">Configures the scalar subquery.</param>
    /// <param name="or">Whether to combine the condition using OR instead of AND.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup WhereSubquery(string column, WhereOperator @operator, Action<ISelectQueryBuilder> configure, bool or = false);

    /// <summary>
    /// Tests membership in a single-column subquery; <paramref name="negated"/> selects NOT IN and <paramref name="or"/> combines using OR.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="configure">Configures the single-column subquery.</param>
    /// <param name="negated">Whether to use NOT IN instead of IN.</param>
    /// <param name="or">Whether to combine the condition using OR instead of AND.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup WhereInSubquery(string column, Action<ISelectQueryBuilder> configure, bool negated = false, bool or = false);

    /// <summary>
    /// Compares two columns using AND, for example <c>"t0"."Id" = "t1"."UserId"</c>.
    /// </summary>
    /// <param name="leftColumn">The left column.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="rightColumn">The right column.</param>
    /// <param name="leftAlias">An optional source alias for the left column.</param>
    /// <param name="rightAlias">An optional source alias for the right column.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup WhereColumns(
        string leftColumn,
        WhereOperator @operator,
        string rightColumn,
        string? leftAlias = null,
        string? rightAlias = null);

    /// <summary>
    /// Adds an EXISTS subquery condition using AND.
    /// </summary>
    /// <param name="configure">Configures the subquery.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup WhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds an EXISTS subquery condition using OR.
    /// </summary>
    /// <param name="configure">Configures the subquery.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup OrWhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using AND.
    /// </summary>
    /// <param name="configure">Configures the subquery.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup WhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using OR.
    /// </summary>
    /// <param name="configure">Configures the subquery.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup OrWhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a parameterized column condition using AND.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using AND.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using OR.
    /// </summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup Where(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup AndWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a nested parenthesized group using OR.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup OrWhere(Action<IWhereGroup> configure);
}

/// <summary>
/// Builds a parenthesized group of conditions using mapped properties.
/// </summary>
/// <example><c>("Name" = @p0 OR "Name" = @p1)</c>.</example>
/// <typeparam name="T">The model mapped to the outer query's table.</typeparam>
public interface IWhereGroup<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Adds a mapped JSON text comparison to the condition group.</summary>
    /// <param name="property">The JSON property.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> WhereJsonText(
        Expression<Func<T, object?>> property,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false);

    /// <summary>Adds a JSON text comparison on a mapped source or joined property.</summary>
    /// <param name="property">The JSON property.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <typeparam name="TSource">The model containing the JSON property.</typeparam>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> WhereJsonText<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        Expression<Func<TSource, object?>> property,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false);

    /// <summary>
    /// Compares a property with a single-column scalar subquery; <paramref name="on"/> optionally correlates it and <paramref name="or"/> combines using OR.
    /// </summary>
    /// <typeparam name="TInner">The model mapped to the subquery table.</typeparam>
    /// <param name="property">Selects the outer property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="configure">Configures the scalar subquery.</param>
    /// <param name="on">An optional correlation between outer and inner properties.</param>
    /// <param name="or">Whether to combine the condition using OR instead of AND.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            WhereOperator @operator,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool or = false);

    /// <summary>
    /// Tests membership in a single-column subquery; <paramref name="negated"/> selects NOT IN,
    /// <paramref name="on"/> optionally correlates it, and <paramref name="or"/> combines using OR.
    /// </summary>
    /// <typeparam name="TInner">The model mapped to the subquery table.</typeparam>
    /// <param name="property">Selects the outer property to compare.</param>
    /// <param name="configure">Configures the single-column subquery.</param>
    /// <param name="on">An optional correlation between outer and inner properties.</param>
    /// <param name="negated">Whether to use NOT IN instead of IN.</param>
    /// <param name="or">Whether to combine the condition using OR instead of AND.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool negated = false,
            bool or = false);

    /// <summary>
    /// Adds an EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <typeparam name="TInner">The model mapped to the subquery table.</typeparam>
    /// <param name="configure">Configures the subquery.</param>
    /// <param name="on">An optional correlation between outer and inner properties.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds an EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <typeparam name="TInner">The model mapped to the subquery table.</typeparam>
    /// <param name="configure">Configures the subquery.</param>
    /// <param name="on">An optional correlation between outer and inner properties.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <typeparam name="TInner">The model mapped to the subquery table.</typeparam>
    /// <param name="configure">Configures the subquery.</param>
    /// <param name="on">An optional correlation between outer and inner properties.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <typeparam name="TInner">The model mapped to the subquery table.</typeparam>
    /// <param name="configure">Configures the subquery.</param>
    /// <param name="on">An optional correlation between outer and inner properties.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>Adds a predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> Where(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> AndWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a predicate using OR.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> OrWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a parameterized property condition using AND.</summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined property using AND.
    /// </summary>
    /// <typeparam name="TSource">The source or joined model containing the property.</typeparam>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized property condition using AND.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined property using AND.
    /// </summary>
    /// <typeparam name="TSource">The source or joined model containing the property.</typeparam>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized property condition using OR.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined property using OR.
    /// </summary>
    /// <typeparam name="TSource">The source or joined model containing the property.</typeparam>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> Where(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a nested parenthesized group using AND.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> AndWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a nested parenthesized group using OR.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <returns>The condition group.</returns>
    IWhereGroup<T> OrWhere(Action<IWhereGroup<T>> configure);
}
