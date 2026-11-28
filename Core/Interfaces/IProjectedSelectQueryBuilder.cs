using System.Linq.Expressions;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface IProjectedSelectQueryBuilder<T>
{
    IProjectedSelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties);
    IProjectedSelectQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IProjectedSelectQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IProjectedSelectQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null);
    IProjectedSelectQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> property,
        SortDirection direction = SortDirection.Ascending);
    IBuiltQuery Build();
}
