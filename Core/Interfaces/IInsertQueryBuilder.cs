using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;

namespace SqlQueryBuilderAot.Interfaces;

public interface IInsertQueryBuilder
{
    IInsertQueryBuilder Into(string table);
    IInsertQueryBuilder Value(string column, object? value);
    IInsertQueryBuilder Columns(params string[] columns);
    IInsertQueryBuilder Values(params object?[] values);
    IInsertQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

public interface IInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    IInsertQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
    IInsertQueryBuilder<T> Values(params object?[] values);
    IInsertQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}
