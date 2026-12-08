// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>
/// Builds a SELECT statement using table and column names.
/// </summary>
/// <example><c>SELECT "Name" FROM "Users" WHERE "Id" = @p0</c>.</example>
public interface ISelectQueryBuilder : IQueryPlanBuilder
{
    /// <summary>
    /// Adds columns to the SELECT list.
    /// </summary>
    /// <param name="columns">The names of the columns to select; use <c>*</c> for all columns.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Select(params string[] columns);

    /// <summary>Adds all source columns to the SELECT list, equivalent to <c>Select("*")</c>.</summary>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder SelectAll();

    /// <summary>
    /// Adds a caller-supplied SQL expression to the SELECT list. Use <c>{0}</c>, <c>{1}</c>, and so on
    /// for values; they are bound as parameters. SQL structure remains the caller's responsibility.
    /// </summary>
    /// <param name="sql">The raw SQL expression.</param>
    /// <param name="alias">The optional output alias.</param>
    /// <param name="parameters">Values referenced by zero-based placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder SelectRaw(string sql, string? alias = null, params object?[] parameters);

    /// <summary>
    /// Selects a column from a specific source alias, for example <c>SELECT "d"."Name"</c>.
    /// Use <c>*</c> to select all columns from the source.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="sourceAlias">The alias of the source containing the column.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder SelectColumn(string column, string sourceAlias);

    /// <summary>Selects a source column and assigns an output name.</summary>
    /// <param name="column">The source column name.</param>
    /// <param name="sourceAlias">The alias of the source containing the column.</param>
    /// <param name="outputAlias">The output column name.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder SelectColumn(string column, string sourceAlias, string outputAlias);

    /// <summary>Extracts a JSON value as text, using SQL NULL for missing values and JSON null.</summary>
    /// <param name="column">The JSON column name.</param>
    /// <param name="path">A path starting with $, using .property names or [non-negative array indexes].</param>
    /// <param name="alias">The output column name.</param>
    /// <param name="sourceAlias">An optional source or joined table alias.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder SelectJsonText(string column, string path, string alias, string? sourceAlias = null);

    /// <summary>Filters rows by extracted JSON text, preserving normal WHERE null and collection rules.</summary>
    /// <param name="column">The JSON column.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <param name="sourceAlias">An optional source or joined table alias.</param>
    /// <returns>The SELECT builder.</returns>
    ISelectQueryBuilder WhereJsonText(
        string column,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false,
        string? sourceAlias = null);

    /// <summary>
    /// Sets the source table and optional alias once, for example <c>FROM "Users" AS "u"</c>.
    /// </summary>
    /// <param name="table">The name of the source table.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder From(string table, string? alias = null);

    /// <summary>Adds a named SELECT as a common table expression.</summary>
    /// <param name="name">The CTE name.</param>
    /// <param name="configure">Configures the query that defines the CTE.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder With(string name, Action<ISelectQueryBuilder> configure);

    /// <summary>Adds a recursive common table expression, typically using UNION or UNION ALL.</summary>
    /// <param name="name">The CTE name referenced by its recursive query.</param>
    /// <param name="configure">Configures the anchor and recursive SELECT branches.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WithRecursive(string name, Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Sets the source once using a SELECT, for example <c>FROM (SELECT "Id" FROM "Users") AS "u"</c>.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder FromSubquery(Action<ISelectQueryBuilder> configure, string alias);

    /// <summary>
    /// Adds a scalar subquery to the SELECT list, for example <c>(SELECT COUNT(*) FROM "Users") AS "Total"</c>.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder SelectSubquery(Action<ISelectQueryBuilder> configure, string alias);

    /// <summary>
    /// Compares a column with a scalar subquery, for example <c>"Id" = (SELECT MAX("Id") FROM "Users")</c>.
    /// Set <paramref name="or"/> to combine using OR.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="or">Whether to combine this condition with the preceding conditions using OR.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WhereSubquery(string column, WhereOperator @operator, Action<ISelectQueryBuilder> configure, bool or = false);

    /// <summary>
    /// Tests membership, for example <c>"Id" IN (SELECT "Id" FROM "Users")</c>;
    /// <paramref name="negated"/> selects NOT IN and <paramref name="or"/> combines using OR.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="negated">Whether to use NOT IN instead of IN.</param>
    /// <param name="or">Whether to combine this condition with the preceding conditions using OR.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WhereInSubquery(string column, Action<ISelectQueryBuilder> configure, bool negated = false, bool or = false);

    /// <summary>
    /// Joins a derived table using an equality between an outer and a derived column,
    /// for example <c>JOIN (SELECT "Id" FROM "Users") AS "u" ON "t"."Id" = "u"."Id"</c>.
    /// </summary>
    /// <param name="joinType">The type of join to apply.</param>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <param name="leftColumn">The name of the column on the left side of the comparison.</param>
    /// <param name="rightColumn">The name of the column on the right side of the comparison.</param>
    /// <param name="leftAlias">The alias qualifying the left column, if any.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder JoinSubquery(
        JoinType joinType,
        Action<ISelectQueryBuilder> configure,
        string alias,
        string? leftColumn = null,
        string? rightColumn = null,
        string? leftAlias = null);

    /// <summary>Joins a named table using an equality between explicitly aliased columns.</summary>
    /// <param name="joinType">The type of join to apply.</param>
    /// <param name="table">The joined table name.</param>
    /// <param name="alias">The SQL alias for the joined table.</param>
    /// <param name="leftColumn">The left-side column, required unless this is a cross join.</param>
    /// <param name="rightColumn">The joined-side column, required unless this is a cross join.</param>
    /// <param name="leftAlias">The alias qualifying the left column; defaults to the source alias.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Join(
        JoinType joinType,
        string table,
        string alias,
        string? leftColumn = null,
        string? rightColumn = null,
        string? leftAlias = null);

    /// <summary>
    /// Selects distinct result rows, using <c>SELECT DISTINCT</c>.
    /// </summary>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Distinct();

    /// <summary>
    /// Adds grouping columns, for example <c>GROUP BY "Name"</c>.
    /// </summary>
    /// <param name="columns">The names of the columns to select or group by.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder GroupBy(params string[] columns);

    /// <summary>
    /// Adds an aggregate to the SELECT list, for example <c>COUNT(*) AS "Total"</c>.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Select(AggregateFunction function, string? column = null, string? alias = null);

    /// <summary>
    /// Adds an aggregate filter, for example <c>HAVING COUNT(*) > @p0</c>.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Having(
        AggregateFunction function,
        WhereOperator @operator,
        object? value,
        string? column = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a filter on a grouped column to HAVING.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Having(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a comparison between two columns using AND, optionally qualifying each with an alias.
    /// </summary>
    /// <param name="leftColumn">The name of the column on the left side of the comparison.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="rightColumn">The name of the column on the right side of the comparison.</param>
    /// <param name="leftAlias">The alias qualifying the left column, if any.</param>
    /// <param name="rightAlias">The alias qualifying the right column, if any.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WhereColumns(
        string leftColumn,
        WhereOperator @operator,
        string rightColumn,
        string? leftAlias = null,
        string? rightAlias = null);

    /// <summary>
    /// Adds an EXISTS subquery condition using AND.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds an EXISTS subquery condition using OR.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder OrWhereExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using AND.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a NOT EXISTS subquery condition using OR.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder OrWhereNotExists(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds an ordering, for example <c>ORDER BY "Name" ASC</c>.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder OrderBy(string column);

    /// <summary>
    /// Adds a descending ordering, for example <c>ORDER BY "Name" DESC</c>.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder OrderByDescending(string column);

    /// <summary>Sets the maximum number of returned rows. Can only be specified once per query.</summary>
    /// <param name="count">A non-negative row count.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Limit(int count);

    /// <summary>Sets the number of rows to skip. Can only be specified once per query. Requires a limit before building.</summary>
    /// <param name="count">A non-negative row count.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Offset(int count);

    /// <summary>Adds a SELECT branch with duplicate rows removed from the combined results.</summary>
    /// <param name="configure">Configures a branch whose selected columns match this query.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Union(Action<ISelectQueryBuilder> configure);

    /// <summary>Adds a SELECT branch while preserving duplicate rows.</summary>
    /// <param name="configure">Configures a branch whose selected columns match this query.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder UnionAll(Action<ISelectQueryBuilder> configure);

    /// <summary>
    /// Adds a parameterized column condition using AND, for example <c>WHERE "Id" = @p0</c>.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized column condition using AND.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a caller-supplied SQL predicate using AND. Use zero-based placeholders such as <c>{0}</c>
    /// for values; raw SQL structure remains the caller's responsibility.
    /// </summary>
    /// <param name="sql">The raw SQL predicate.</param>
    /// <param name="parameters">Values referenced by zero-based placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder WhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a caller-supplied SQL predicate using AND.</summary>
    /// <param name="sql">The raw SQL predicate.</param>
    /// <param name="parameters">Values referenced by zero-based placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder AndWhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a caller-supplied SQL predicate using OR.</summary>
    /// <param name="sql">The raw SQL predicate.</param>
    /// <param name="parameters">Values referenced by zero-based placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder OrWhereRaw(string sql, params object?[] parameters);

    /// <summary>
    /// Adds a parameterized column condition using OR.
    /// </summary>
    /// <param name="column">The name of the column to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder Where(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder AndWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The rendered SQL and its parameters.</returns>
    ISelectQueryBuilder OrWhere(Action<IWhereGroup> configure);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered SQL and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Builds a SELECT statement using properties mapped from <typeparamref name="T"/> and joined types.
/// </summary>
/// <example><c>SELECT "Name" FROM "Users" WHERE "Id" = @p0</c>.</example>
/// <typeparam name="T">The root model type.</typeparam>
public interface ISelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder
{
    /// <summary>
    /// Replaces the implicit mapped source once, before joins. Output column names must match the outer model's mapped columns.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> FromSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure);

    /// <summary>Adds a name-based common table expression to this typed query.</summary>
    /// <param name="name">The CTE name.</param>
    /// <param name="configure">Configures the query that defines the CTE.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> With(string name, Action<ISelectQueryBuilder> configure);

    /// <summary>Adds a recursive CTE to this typed query, typically using UNION or UNION ALL.</summary>
    /// <param name="name">The CTE name referenced by its recursive query.</param>
    /// <param name="configure">Configures the anchor and recursive SELECT branches.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> WithRecursive(string name, Action<ISelectQueryBuilder> configure);

    /// <summary>Uses a CTE defined on this query as the mapped source table.</summary>
    /// <param name="name">The name of a CTE previously added with <see cref="With"/> or <see cref="WithRecursive"/>.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> FromCte(string name);

    /// <summary>
    /// Adds an aliased single-column scalar subquery to the SELECT list; <paramref name="on"/> optionally correlates it.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> SelectSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, string alias, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Compares a root property with a single-column scalar subquery. The optional <paramref name="on"/> correlates it;
    /// <paramref name="or"/> combines using OR.
    /// </summary>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <param name="or">Whether to combine this condition with the preceding conditions using OR.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            WhereOperator @operator,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool or = false);

    /// <summary>
    /// Tests a root property's membership in a single-column subquery; <paramref name="negated"/> selects NOT IN,
    /// <paramref name="on"/> optionally correlates it, and <paramref name="or"/> combines using OR.
    /// </summary>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <param name="negated">Whether to use NOT IN instead of IN.</param>
    /// <param name="or">Whether to combine this condition with the preceding conditions using OR.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool negated = false,
            bool or = false);

    /// <summary>
    /// Joins a derived table whose output columns match the mapped columns of <typeparamref name="TJoined"/>.
    /// </summary>
    /// <param name="joinType">The type of join to apply.</param>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <param name="inclusivity">Whether the join includes matching rows or only unmatched rows.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <typeparam name="TJoined">The joined model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> JoinSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    /// <summary>
    /// Selects distinct result rows, using <c>SELECT DISTINCT</c>.
    /// </summary>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Distinct();

    /// <summary>
    /// Adds grouping properties, for example <c>GROUP BY "Name"</c>.
    /// </summary>
    /// <param name="properties">Expressions selecting the mapped properties to use.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> GroupBy(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Adds grouping properties from a mapped source or joined type.
    /// </summary>
    /// <param name="properties">Expressions selecting the mapped properties to use.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> GroupBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties);

    /// <summary>
    /// Adds an aggregate on a property, for example <c>SUM("Id") AS "Total"</c>.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select<TValue>(
        AggregateFunction function,
        Expression<Func<T, TValue>> property,
        string? alias = null);

    /// <summary>
    /// Adds an aggregate on a property of a mapped source or joined type.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property, string? alias = null);

    /// <summary>
    /// Adds a columnless aggregate, for example <c>COUNT(*) AS "Total"</c>.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select(AggregateFunction function, string? alias = null);

    /// <summary>
    /// Adds an aliased expression, for example <c>("Id" + @p0) AS "NextId"</c>.
    /// Supported conditional, coalescing, modulo, negation, cast, and absolute-value forms are restricted
    /// to translations that preserve C# behavior for valid mapped values.
    /// </summary>
    /// <param name="expression">The expression to translate into SQL.</param>
    /// <param name="alias">The SQL alias for the source or selected expression.</param>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select<TValue>(Expression<Func<T, TValue>> expression, string alias);

    /// <summary>
    /// Selects a typed projection whose properties can be used in a subsequent outer query.
    /// </summary>
    /// <example>
    /// <code>
    /// var query = queries.CreateSelect&lt;User&gt;()
    ///     .Select(user => new { Taha = user.Name })
    ///     .Select(result => result.Taha)
    ///     .Build();
    /// // SELECT "projection"."Taha" FROM (SELECT "Name" AS "Taha" FROM "Users") AS "projection"
    /// </code>
    /// </example>
    /// <param name="projection">An expression defining the projected result.</param>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <returns>A builder for the projected query.</returns>
    IProjectedSelectQueryBuilder<TResult> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(
        Expression<Func<T, TResult>> projection);

    /// <summary>
    /// Adds an aggregate filter on a property, for example <c>HAVING SUM("Id") > @p0</c>.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Having<TValue>(
        AggregateFunction function,
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value,
        object? upperBound = null);

    /// <summary>
    /// Adds an aggregate filter on a property of a mapped source or joined type.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
            AggregateFunction function,
            Expression<Func<TSource, TValue>> property,
            WhereOperator @operator,
            object? value,
            object? upperBound = null);

    /// <summary>
    /// Adds a columnless aggregate filter, for example <c>HAVING COUNT(*) > @p0</c>.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Having(
        AggregateFunction function,
        WhereOperator @operator,
        object? value,
        object? upperBound = null);

    /// <summary>
    /// Adds a HAVING condition on a grouped property.
    /// </summary>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Having<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>
    /// Adds a HAVING condition on a grouped property of a mapped source or joined type.
    /// </summary>
    /// <param name="property">An expression selecting the mapped property to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The selected property or expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
            Expression<Func<TSource, TValue>> property,
            WhereOperator @operator,
            object? value = null,
            object? upperBound = null);

    /// <summary>
    /// Adds an EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds an EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using AND; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds a NOT EXISTS subquery using OR; <paramref name="on"/> optionally correlates it to the outer row.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <typeparam name="TInner">The inner query model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    /// <summary>
    /// Adds mapped properties to the SELECT list.
    /// </summary>
    /// <param name="properties">Expressions selecting the mapped properties to use.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);

    /// <summary>Adds all source columns to the SELECT list.</summary>
    /// <param name="wildcard">Must be <c>*</c>. With joins, selects columns from every source.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select(string wildcard);

    /// <summary>Adds all source columns, including joined sources, equivalent to <c>Select("*")</c>.</summary>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> SelectAll();

    /// <summary>
    /// Adds a caller-supplied SQL expression to the SELECT list. Use zero-based placeholders for bound values.
    /// SQL structure remains the caller's responsibility.
    /// </summary>
    /// <param name="sql">The raw SQL expression.</param>
    /// <param name="alias">The optional output alias.</param>
    /// <param name="parameters">Values referenced by zero-based placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> SelectRaw(string sql, string? alias = null, params object?[] parameters);

    /// <summary>Extracts a mapped JSON property's value as text, using SQL NULL for missing values and JSON null.</summary>
    /// <param name="property">The mapped JSON property.</param>
    /// <param name="path">A path starting with $, using .property names or [non-negative array indexes].</param>
    /// <param name="alias">The output column name.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> SelectJsonText(Expression<Func<T, object?>> property, string path, string alias);

    /// <summary>Filters rows by extracted JSON text from a mapped property.</summary>
    /// <param name="property">The JSON property.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <returns>The SELECT builder.</returns>
    ISelectQueryBuilder<T> WhereJsonText(
        Expression<Func<T, object?>> property,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false);

    /// <summary>Filters rows using a JSON property of a mapped source or joined type.</summary>
    /// <param name="property">The JSON property.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">A string, string collection, or lower string bound.</param>
    /// <param name="upperBound">The upper string bound for BETWEEN.</param>
    /// <param name="or">Whether to combine using OR instead of AND.</param>
    /// <typeparam name="TSource">The model containing the JSON property.</typeparam>
    /// <returns>The SELECT builder.</returns>
    ISelectQueryBuilder<T> WhereJsonText<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        Expression<Func<TSource, object?>> property,
        string path,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null,
        bool or = false);

    /// <summary>Extracts text from a JSON property of a mapped source or joined type.</summary>
    /// <param name="property">The mapped JSON property.</param>
    /// <param name="path">A path starting with $, using .property names or [non-negative array indexes].</param>
    /// <param name="alias">The output column name.</param>
    /// <typeparam name="TSource">The model containing the JSON property.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> SelectJsonText<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        Expression<Func<TSource, object?>> property, string path, string alias);

    /// <summary>
    /// Adds properties of a mapped source or joined type to the SELECT list.
    /// </summary>
    /// <param name="properties">Expressions selecting the mapped properties to use.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties);

    /// <summary>Selects mapped properties from a specific alias, including repeated model types.</summary>
    /// <param name="alias">The alias of the source containing the properties.</param>
    /// <param name="properties">The mapped properties to select.</param>
    /// <typeparam name="TSource">The mapped model type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> SelectAs<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        string alias,
        params Expression<Func<TSource, object?>>[] properties);

    /// <summary>
    /// Adds an ordering by a mapped property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> property);

    /// <summary>
    /// Adds a descending ordering by a mapped property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrderByDescending<TValue>(Expression<Func<T, TValue>> property);

    /// <summary>Sets the maximum number of returned rows. Can only be specified once per query.</summary>
    /// <param name="count">A non-negative row count.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Limit(int count);

    /// <summary>Sets the number of rows to skip. Can only be specified once per query. Requires a limit before building.</summary>
    /// <param name="count">A non-negative row count.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Offset(int count);

    /// <summary>Adds a typed SELECT branch with duplicate rows removed from the combined results.</summary>
    /// <param name="configure">Configures a branch whose selected columns match this query.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Union(Action<ISelectQueryBuilder<T>> configure);

    /// <summary>Adds a typed SELECT branch while preserving duplicate rows.</summary>
    /// <param name="configure">Configures a branch whose selected columns match this query.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> UnionAll(Action<ISelectQueryBuilder<T>> configure);

    /// <summary>
    /// Adds an ordering on a mapped source or joined type using a property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrderBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property);

    /// <summary>
    /// Adds a descending ordering on a mapped source or joined type using a property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrderByDescending<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property);

    /// <summary>Adds a predicate using AND. Supports direct property comparisons and logical combinations.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Where(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a predicate using AND.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a predicate using OR.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate);

    /// <summary>Adds a caller-supplied SQL predicate using AND.</summary>
    /// <param name="sql">The raw SQL predicate with zero-based placeholders.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> WhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a caller-supplied SQL predicate using AND.</summary>
    /// <param name="sql">The raw SQL predicate with zero-based placeholders.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> AndWhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a caller-supplied SQL predicate using OR.</summary>
    /// <param name="sql">The raw SQL predicate with zero-based placeholders.</param>
    /// <param name="parameters">Values referenced by placeholders.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhereRaw(string sql, params object?[] parameters);

    /// <summary>Adds a parameterized condition on a mapped property or supported expression using AND.</summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined type using a property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped property or supported expression using AND.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined type using a property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped property or supported expression using OR.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parameterized condition on a mapped source or joined type using a property or supported expression.
    /// </summary>
    /// <param name="property">An expression selecting a mapped property or supported expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TValue">The expression value type.</typeparam>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using AND.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a parenthesized condition group using OR.
    /// </summary>
    /// <param name="configure">The callback that configures the nested query or condition group.</param>
    /// <returns>The current query builder.</returns>
    ISelectQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);

    /// <summary>
    /// Adds a join from the root type, for example <c>LEFT JOIN "Badges" AS "t1" ON ...</c>.
    /// </summary>
    /// <param name="joinType">The type of join to apply.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <param name="inclusivity">Whether the join includes matching rows or only unmatched rows.</param>
    /// <typeparam name="TJoined">The joined model type.</typeparam>
    /// <returns>A builder exposing the root as Left and the joined model as Right in filters.</returns>
    IJoinedSelectQueryBuilder<T, T, TJoined> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            Expression<Func<T, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    /// <summary>
    /// Adds a join from a mapped source or previously joined type.
    /// </summary>
    /// <param name="joinType">The type of join to apply.</param>
    /// <param name="on">The predicate relating the outer row to the joined or inner row, if supplied.</param>
    /// <param name="inclusivity">Whether the join includes matching rows or only unmatched rows.</param>
    /// <typeparam name="TSource">The model type containing the selected property.</typeparam>
    /// <typeparam name="TJoined">The joined model type.</typeparam>
    /// <returns>A builder exposing the source as Left and the joined model as Right in filters.</returns>
    IJoinedSelectQueryBuilder<T, TSource, TJoined> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            Expression<Func<TSource, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    /// <summary>Adds a join using explicit aliases, allowing the same model type to appear more than once.</summary>
    /// <param name="joinType">The type of join to apply.</param>
    /// <param name="sourceAlias">The alias of the source model, which may be the root or a previous join.</param>
    /// <param name="joinedAlias">The unique SQL alias for the joined model.</param>
    /// <param name="on">The predicate relating the source and joined models, if supplied.</param>
    /// <param name="inclusivity">Whether the join includes matching rows or only unmatched rows.</param>
    /// <typeparam name="TSource">The source model type.</typeparam>
    /// <typeparam name="TJoined">The joined model type.</typeparam>
    /// <returns>A builder exposing the two aliases as Left and Right in joined filters.</returns>
    IJoinedSelectQueryBuilder<T, TSource, TJoined> JoinAs<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            string sourceAlias,
            string joinedAlias,
            Expression<Func<TSource, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered SQL and its parameters.</returns>
    IBuiltQuery Build();
}
