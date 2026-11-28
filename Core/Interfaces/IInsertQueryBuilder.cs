using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Starts an INSERT statement by selecting its table.
/// </summary>
/// <example><c>INSERT INTO "Users" ("Name") VALUES (@p0)</c></example>
public interface IInsertQueryBuilder
{
    /// <summary>
    /// Specifies the destination table.
    /// </summary>
    IInsertTargetQueryBuilder Into(string table);
}

/// <summary>
/// Chooses between a single-row insert and a column-list insert.
/// </summary>
public interface IInsertTargetQueryBuilder
{
    /// <summary>
    /// Adds a column and parameterized value for a single row.
    /// </summary>
    ISingleRowInsertQueryBuilder Value(string column, object? value);
    /// <summary>
    /// Adds columns for rows subsequently supplied with <c>Values</c>.
    /// </summary>
    IInsertColumnsQueryBuilder Columns(params string[] columns);
}

/// <summary>
/// Builds a single-row INSERT from column-value pairs.
/// </summary>
public interface ISingleRowInsertQueryBuilder
{
    /// <summary>
    /// Adds another column and parameterized value to the row.
    /// </summary>
    ISingleRowInsertQueryBuilder Value(string column, object? value);
    /// <summary>
    /// Adds returned columns, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    IInsertReturningQueryBuilder Returning(params string[] columns);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Collects columns before adding rows to an INSERT.
/// </summary>
public interface IInsertColumnsQueryBuilder
{
    /// <summary>
    /// Adds columns to the INSERT column list.
    /// </summary>
    IInsertColumnsQueryBuilder Columns(params string[] columns);
    /// <summary>
    /// Adds a row of values in column order, for example <c>VALUES (@p0, @p1)</c>.
    /// </summary>
    IMultiRowInsertQueryBuilder Values(params object?[] values);
}

/// <summary>
/// Builds an INSERT with one or more value rows.
/// </summary>
public interface IMultiRowInsertQueryBuilder
{
    /// <summary>
    /// Adds another row in column order, for example <c>VALUES (@p0), (@p1)</c>.
    /// </summary>
    IMultiRowInsertQueryBuilder Values(params object?[] values);
    /// <summary>
    /// Adds returned columns, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    IInsertReturningQueryBuilder Returning(params string[] columns);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Completes an INSERT that returns columns.
/// </summary>
public interface IInsertReturningQueryBuilder
{
    /// <summary>
    /// Adds columns to the RETURNING list.
    /// </summary>
    IInsertReturningQueryBuilder Returning(params string[] columns);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Starts an INSERT for the table mapped to <typeparamref name="T"/>.
/// </summary>
/// <example><c>INSERT INTO "Users" ("Name") VALUES (@p0)</c></example>
public interface IInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds a property and parameterized value for a single row.
    /// </summary>
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    /// <summary>
    /// Adds properties whose values will be read from rows supplied with <c>Values</c>.
    /// </summary>
    IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
}

/// <summary>
/// Builds a single-row INSERT from typed property-value pairs.
/// </summary>
public interface ISingleRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds another property and parameterized value to the row.
    /// </summary>
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);
    /// <summary>
    /// Adds returned properties, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Collects typed properties before adding rows to an INSERT.
/// </summary>
public interface IInsertColumnsQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds properties to the INSERT column list.
    /// </summary>
    IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Adds rows using the selected property values, for example <c>VALUES (@p0), (@p1)</c>.
    /// </summary>
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
}

/// <summary>
/// Builds a typed INSERT with one or more value rows.
/// </summary>
public interface IMultiRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds more rows using the selected property values.
    /// </summary>
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
    /// <summary>
    /// Adds returned properties, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Completes a typed INSERT that returns properties.
/// </summary>
public interface IInsertReturningQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds properties to the RETURNING list.
    /// </summary>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    IBuiltQuery Build();
}
