using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface IUpdateQueryBuilder
{
    IUpdateSetQueryBuilder Table(string table);
}

public interface IUpdateSetQueryBuilder
{
    IUpdateAssignmentsQueryBuilder Set(string column, object? value);
}

public interface IUpdateAssignmentsQueryBuilder : IUpdateFilterQueryBuilder
{
    IUpdateAssignmentsQueryBuilder Set(string column, object? value);
}

public interface IUpdateFilterQueryBuilder
{
    IUpdateReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateReadyQueryBuilder Where(Action<IWhereGroup> configure);
    IUpdateReadyQueryBuilder AndWhere(Action<IWhereGroup> configure);
    IUpdateReadyQueryBuilder OrWhere(Action<IWhereGroup> configure);
    IUpdateReadyQueryBuilder AllowAllRows();
}

public interface IUpdateReadyQueryBuilder : IUpdateFilterQueryBuilder
{
    IBuiltQuery Build();
}

public interface IUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
}

public interface IUpdateAssignmentsQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateFilterQueryBuilder<T>
{
    IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);
}

public interface IUpdateFilterQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IUpdateReadyQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateReadyQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateReadyQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IUpdateReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);
    IUpdateReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);
    IUpdateReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);
    IUpdateReadyQueryBuilder<T> AllowAllRows();
}

public interface IUpdateReadyQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateFilterQueryBuilder<T>
{
    IBuiltQuery Build();
}
