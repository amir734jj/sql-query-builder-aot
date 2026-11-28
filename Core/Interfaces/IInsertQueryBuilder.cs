using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;

namespace SqlQueryBuilderAot.Interfaces;

public interface IInsertQueryBuilder
{
    IInsertTargetQueryBuilder Into(string table);
}

public interface IInsertTargetQueryBuilder
{
    ISingleRowInsertQueryBuilder Value(string column, object? value);
    IInsertColumnsQueryBuilder Columns(params string[] columns);
}

public interface ISingleRowInsertQueryBuilder
{
    ISingleRowInsertQueryBuilder Value(string column, object? value);
    IInsertReturningQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

public interface IInsertColumnsQueryBuilder
{
    IInsertColumnsQueryBuilder Columns(params string[] columns);
    IMultiRowInsertQueryBuilder Values(params object?[] values);
}

public interface IMultiRowInsertQueryBuilder
{
    IMultiRowInsertQueryBuilder Values(params object?[] values);
    IInsertReturningQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

public interface IInsertReturningQueryBuilder
{
    IInsertReturningQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

public interface IInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
}

public interface ISingleRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}

public interface IInsertColumnsQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
}

public interface IMultiRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}

public interface IInsertReturningQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}
