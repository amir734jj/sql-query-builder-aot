using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface IDeleteQueryBuilder
{
    IDeleteFilterQueryBuilder From(string table);
}

public interface IDeleteFilterQueryBuilder
{
    IDeleteReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteReadyQueryBuilder Where(Action<IWhereGroup> configure);
    IDeleteReadyQueryBuilder AndWhere(Action<IWhereGroup> configure);
    IDeleteReadyQueryBuilder OrWhere(Action<IWhereGroup> configure);
    IDeleteReadyQueryBuilder AllowAllRows();
}

public interface IDeleteReadyQueryBuilder : IDeleteFilterQueryBuilder
{
    IBuiltQuery Build();
}

public interface IDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IDeleteFilterQueryBuilder<T>
{
}

public interface IDeleteFilterQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IDeleteReadyQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteReadyQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteReadyQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);
    IDeleteReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);
    IDeleteReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);
    IDeleteReadyQueryBuilder<T> AllowAllRows();
}

public interface IDeleteReadyQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IDeleteFilterQueryBuilder<T>
{
    IBuiltQuery Build();
}
