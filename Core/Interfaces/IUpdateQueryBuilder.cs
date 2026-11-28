using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface IUpdateQueryBuilder
{
    IUpdateQueryBuilder Table(string table);
    IUpdateQueryBuilder Set(string column, object? value);
    IUpdateQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateQueryBuilder Where(Action<IWhereGroup> configure);
    IUpdateQueryBuilder AndWhere(Action<IWhereGroup> configure);
    IUpdateQueryBuilder OrWhere(Action<IWhereGroup> configure);
    IUpdateQueryBuilder AllowAllRows();
    IBuiltQuery Build();
}

public interface IUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IUpdateQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
    IUpdateQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);
    IUpdateQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);
    IUpdateQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);
    IUpdateQueryBuilder<T> AllowAllRows();
    IBuiltQuery Build();
}
