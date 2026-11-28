using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface ISelectQueryBuilder
{
    ISelectQueryBuilder Select(params string[] columns);

    ISelectQueryBuilder From(string table, string? alias = null);

    ISelectQueryBuilder Distinct();

    ISelectQueryBuilder GroupBy(params string[] columns);

    ISelectQueryBuilder Select(AggregateFunction function, string? column = null, string? alias = null);

    ISelectQueryBuilder Having(AggregateFunction function, WhereOperator @operator, object? value,
        string? column = null, object? upperBound = null);

    ISelectQueryBuilder Having(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null);

    ISelectQueryBuilder WhereExists(Action<ISelectQueryBuilder> configure);

    ISelectQueryBuilder OrWhereExists(Action<ISelectQueryBuilder> configure);

    ISelectQueryBuilder WhereNotExists(Action<ISelectQueryBuilder> configure);

    ISelectQueryBuilder OrWhereNotExists(Action<ISelectQueryBuilder> configure);

    ISelectQueryBuilder OrderBy(string column, SortDirection direction = SortDirection.Ascending);

    ISelectQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder Where(Action<IWhereGroup> configure);

    ISelectQueryBuilder AndWhere(Action<IWhereGroup> configure);

    ISelectQueryBuilder OrWhere(Action<IWhereGroup> configure);

    IBuiltQuery Build();
}

public interface ISelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    ISelectQueryBuilder<T> Distinct();

    ISelectQueryBuilder<T> GroupBy(params Expression<Func<T, object?>>[] properties);

    ISelectQueryBuilder<T> GroupBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties);

    ISelectQueryBuilder<T> Select<TValue>(AggregateFunction function,
        Expression<Func<T, TValue>> property, string? alias = null);

    ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property, string? alias = null);

    ISelectQueryBuilder<T> Select(AggregateFunction function, string? alias = null);

    ISelectQueryBuilder<T> Select<TValue>(Expression<Func<T, TValue>> expression, string alias);

    IProjectedSelectQueryBuilder<TResult> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(
        Expression<Func<T, TResult>> projection);

    ISelectQueryBuilder<T> Having<TValue>(AggregateFunction function, Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null);

    ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null);

    ISelectQueryBuilder<T> Having(AggregateFunction function, WhereOperator @operator, object? value,
        object? upperBound = null);

    ISelectQueryBuilder<T> Having<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null);

    ISelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);

    ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties);

    ISelectQueryBuilder<T> OrderBy<TValue>(
        Expression<Func<T, TValue>> property, SortDirection direction = SortDirection.Ascending);

    ISelectQueryBuilder<T> OrderBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, SortDirection direction = SortDirection.Ascending);

    ISelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    ISelectQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);

    ISelectQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);

    ISelectQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);

    ISelectQueryBuilder<T> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Expression<Func<T, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    ISelectQueryBuilder<T> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Expression<Func<TSource, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive);

    IBuiltQuery Build();
}
