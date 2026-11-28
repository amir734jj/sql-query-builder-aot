using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface IDeleteQueryBuilder
{
    IDeleteQueryBuilder From(string table);
    IDeleteQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteQueryBuilder Where(Action<IWhereGroup> configure);
    IDeleteQueryBuilder AndWhere(Action<IWhereGroup> configure);
    IDeleteQueryBuilder OrWhere(Action<IWhereGroup> configure);
    IDeleteQueryBuilder AllowAllRows();
    IBuiltQuery Build();
}

public interface IDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IDeleteQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IDeleteQueryBuilder<T> Where(Action<IWhereGroup<T>> configure);
    IDeleteQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure);
    IDeleteQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure);
    IDeleteQueryBuilder<T> AllowAllRows();
    IBuiltQuery Build();
}
