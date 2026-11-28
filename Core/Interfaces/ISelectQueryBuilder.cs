using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Builds a SELECT statement using table and column names.
/// </summary>
/// <example><c>SELECT "Name" FROM "Users" WHERE "Id" = @p0</c></example>
public interface ISelectQueryBuilder
{
    /// <summary>
    /// Adds columns to the SELECT list.
    /// </summary>
    ISelectQueryBuilder Select(params string[] columns);

    /// <summary>
    /// Sets the source table and optional alias, for example <c>FROM "Users" AS "u"</c>.
    /// </summary>
    ISelectQueryBuilder From(string table, string? alias = null);

    /// <summary>
    /// Selects distinct result rows, using <c>SELECT DISTINCT</c>.
    /// </summary>
    ISelectQueryBuilder Distinct();

    /// <summary>
    /// Adds grouping columns, for example <c>GROUP BY "Name"</c>.
    /// </summary>
    ISelectQueryBuilder GroupBy(params string[] columns);

    /// <summary>
    /// Adds an aggregate to the SELECT list, for example <c>COUNT(*) AS "Total"</c>.
    /// </summary>
    ISelectQueryBuilder Select(AggregateFunction function, string? column = null, string? alias = null);

    /// <summary>
    /// Adds an aggregate filter, for example <c>HAVING COUNT(*) &gt; @p0</c>.
    /// </summary>
    ISelectQueryBuilder Having(AggregateFunction function, WhereOperator @operator, object? value,
        string? column = null, object? upperBound = null);

    /// <summary>
    /// Adds a filter on a grouped column to HAVING.
    /// </summary>
    ISelectQueryBuilder Having(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a comparison between two columns using AND, optionally qualifying each with an alias.
    /// </summary>
    ISelectQueryBuilder WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null);

    /// <summary>
    /// Adds an EXISTS subquery condition using AND.
    /// </summary>
    ISelectQueryBuilder WhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds an EXISTS subquery condition using OR.
    /// </summary>
    ISelectQueryBuilder OrWhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using AND.
    /// </summary>
    ISelectQueryBuilder WhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using OR.
    /// </summary>
    ISelectQueryBuilder OrWhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds an ordering, for example <c>ORDER BY "Name" ASC</c>.
    /// </summary>
    ISelectQueryBuilder OrderBy(string column, SortDirection direction = SortDirection.Ascending);

    /// <summary>
    /// Adds a parameterized column condition using AND, for example <c>WHERE "Id" = @p0</c>.
    /// </summary>
    ISelectQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using AND.
    /// </summary>
    ISelectQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using OR.
    /// </summary>
    ISelectQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    ISelectQueryBuilder Where(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    ISelectQueryBuilder AndWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    ISelectQueryBuilder OrWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Builds a SELECT statement using properties mapped from <typeparamref name="T"/> and joined types.
/// </summary>
/// <example><c>SELECT "Name" FROM "Users" WHERE "Id" = @p0</c></example>
public interface ISelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Selects distinct result rows, using <c>SELECT DISTINCT</c>.
    /// </summary>
    ISelectQueryBuilder<T> Distinct();

    /// <summary>
    /// Adds grouping properties, for example <c>GROUP BY "Name"</c>.
    /// </summary>
    ISelectQueryBuilder<T> GroupBy(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Adds grouping properties from a mapped source or joined type.
    /// </summary>
    ISelectQueryBuilder<T> GroupBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties);

    /// <summary>
    /// Adds an aggregate on a property, for example <c>SUM("Id") AS "Total"</c>.
    /// </summary>
    ISelectQueryBuilder<T> Select<TValue>(AggregateFunction function,
        Expression<Func<T, TValue>> property, string? alias = null);

    /// <summary>
    /// Adds an aggregate on a property of a mapped source or joined type.
    /// </summary>
    ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property, string? alias = null);

    /// <summary>
    /// Adds a columnless aggregate, for example <c>COUNT(*) AS "Total"</c>.
    /// </summary>
    ISelectQueryBuilder<T> Select(AggregateFunction function, string? alias = null);

    /// <summary>
    /// Adds an aliased expression, for example <c>("Id" + @p0) AS "NextId"</c>.
    /// </summary>
    ISelectQueryBuilder<T> Select<TValue>(Expression<Func<T, TValue>> expression, string alias);

    /// <summary>
    /// Selects a typed projection whose properties can be used in a subsequent outer query.
    /// </summary>
    /// <example>
    /// <code>
    /// var query = queries.CreateSelect&lt;User&gt;()
    ///     .Select(user =&gt; new { Taha = user.Name })
    ///     .Select(result =&gt; result.Taha)
    ///     .Build();
    /// // SELECT "projection"."Taha" FROM (SELECT "Name" AS "Taha" FROM "Users") AS "projection"
    /// </code>
    /// </example>
    IProjectedSelectQueryBuilder<TResult> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(
        Expression<Func<T, TResult>> projection);

    /// <summary>
    /// Adds an aggregate filter on a property, for example <c>HAVING SUM("Id") &gt; @p0</c>.
    /// </summary>
    ISelectQueryBuilder<T> Having<TValue>(AggregateFunction function, Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null);

    /// <summary>
    /// Adds an aggregate filter on a property of a mapped source or joined type.
    /// </summary>
    ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null);

    /// <summary>
    /// Adds a columnless aggregate filter, for example <c>HAVING COUNT(*) &gt; @p0</c>.
    /// </summary>
    ISelectQueryBuilder<T> Having(AggregateFunction function, WhereOperator @operator, object? value,
        object? upperBound = null);

    /// <summary>
    /// Adds a HAVING condition on a grouped property.
    /// </summary>
    ISelectQueryBuilder<T> Having<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a HAVING condition on a grouped property of a mapped source or joined type.
    /// </summary>
    ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds an EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds an EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds mapped properties to the SELECT list.
    /// </summary>
    ISelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Adds properties of a mapped source or joined type to the SELECT list.
    /// </summary>
    ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties);

    /// <summary>
    /// Adds a property ordering, for example <c>ORDER BY "Name" ASC</c>.
    /// </summary>
    ISelectQueryBuilder<T> OrderBy<TValue>(
        Expression<Func<T, TValue>> property, SortDirection direction = SortDirection.Ascending);

    /// <summary>
    /// Adds an ordering on a property of a mapped source or joined type.
    /// </summary>
    ISelectQueryBuilder<T> OrderBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, SortDirection direction = SortDirection.Ascending);

    /// <summary>
    /// Adds a parameterized property condition using AND, for example <c>WHERE "Id" = @p0</c>.
    /// </summary>
    ISelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a property of a mapped source or joined type using AND.
    /// </summary>
    ISelectQueryBuilder<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized property condition using AND.
    /// </summary>
    ISelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a property of a mapped source or joined type using AND.
    /// </summary>
    ISelectQueryBuilder<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized property condition using OR.
    /// </summary>
    ISelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a property of a mapped source or joined type using OR.
    /// </summary>
    ISelectQueryBuilder<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    ISelectQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    ISelectQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    ISelectQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a join from the root type, for example <c>LEFT JOIN "Badges" AS "t1" ON ...</c>.
    /// </summary>
    ISelectQueryBuilder<T> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Expression<Func<T, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    /// <summary>
    /// Adds a join from a mapped source or previously joined type.
    /// </summary>
    ISelectQueryBuilder<T> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Expression<Func<TSource, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}
