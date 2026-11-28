using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;

namespace SqlQueryBuilderAot.Interfaces;

public interface IInsertQueryBuilder
{
    IInsertQueryBuilder Into(string table);
    ISingleRowInsertQueryBuilder Value(string column, object? value);
    IMultiRowInsertQueryBuilder Columns(params string[] columns);
    IMultiRowInsertQueryBuilder Values(params object?[] values);
    IInsertQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

/// <summary>Builds one row from column/value pairs; it cannot be combined with multi-row values.</summary>
public interface ISingleRowInsertQueryBuilder
{
    ISingleRowInsertQueryBuilder Into(string table);
    ISingleRowInsertQueryBuilder Value(string column, object? value);
    ISingleRowInsertQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

/// <summary>Builds rows using a shared column list and positional values.</summary>
public interface IMultiRowInsertQueryBuilder
{
    IMultiRowInsertQueryBuilder Into(string table);
    IMultiRowInsertQueryBuilder Columns(params string[] columns);
    IMultiRowInsertQueryBuilder Values(params object?[] values);
    IMultiRowInsertQueryBuilder Returning(params string[] columns);
    IBuiltQuery Build();
}

public interface IInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    IMultiRowInsertQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
    /// <summary>Adds model rows using the properties already selected with Columns.</summary>
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
    IInsertQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}

/// <summary>Builds one row from typed property/value pairs.</summary>
public interface ISingleRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    ISingleRowInsertQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}

/// <summary>Builds rows from model instances, using the properties selected by Columns.</summary>
public interface IMultiRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IMultiRowInsertQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
    /// <summary>Adds model rows using the properties already selected with Columns.</summary>
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
    IMultiRowInsertQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    IBuiltQuery Build();
}
