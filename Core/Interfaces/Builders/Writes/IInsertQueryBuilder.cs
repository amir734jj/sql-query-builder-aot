// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>
/// Starts an INSERT statement by selecting its table.
/// </summary>
/// <example><c>INSERT INTO "Users" ("Name") VALUES (@p0)</c>.</example>
public interface IInsertQueryBuilder
{
    /// <summary>
    /// Specifies the destination table.
    /// </summary>
    /// <param name="table">The destination table.</param>
    /// <returns>A builder for choosing insert values.</returns>
    IInsertTargetQueryBuilder Into(string table);
}

/// <summary>
/// Chooses between a single-row insert and a column-list insert.
/// </summary>
public interface IInsertTargetQueryBuilder
{
    /// <summary>Inserts serialized JSON using the dialect's parameterized JSON conversion.</summary>
    /// <param name="column">The JSON column.</param>
    /// <param name="json">Serialized JSON text; null means SQL NULL.</param>
    /// <returns>The single-row insert builder.</returns>
    ISingleRowInsertQueryBuilder ValueJson(string column, string? json);

    /// <summary>
    /// Adds a column and parameterized value for a single row.
    /// </summary>
    /// <param name="column">The column to insert.</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>A builder for the single-row insert.</returns>
    ISingleRowInsertQueryBuilder Value(string column, object? value);

    /// <summary>
    /// Adds columns for rows subsequently supplied with <c>Values</c>.
    /// </summary>
    /// <param name="columns">The columns whose values will be supplied.</param>
    /// <returns>A builder for adding columns and rows.</returns>
    IInsertColumnsQueryBuilder Columns(params string[] columns);
}

/// <summary>
/// Builds a single-row INSERT from column-value pairs.
/// </summary>
public interface ISingleRowInsertQueryBuilder : IQueryPlanBuilder
{
    /// <summary>Selects a PostgreSQL/SQLite conflict target; an empty list is allowed only for DoNothing.</summary>
    /// <param name="columns">The unique-key columns.</param>
    /// <returns>A conflict-action builder.</returns>
    IInsertConflictQueryBuilder OnConflict(params string[] columns);

    /// <summary>Updates on any duplicate key in MySQL/MariaDB, without selecting a particular unique key.</summary>
    /// <returns>A builder for the update assignments.</returns>
    IUpsertSetQueryBuilder OnDuplicateKeyUpdate();

    /// <summary>Inserts another serialized JSON document.</summary>
    /// <param name="column">The JSON column.</param>
    /// <param name="json">Serialized JSON text; null means SQL NULL.</param>
    /// <returns>The single-row insert builder.</returns>
    ISingleRowInsertQueryBuilder ValueJson(string column, string? json);

    /// <summary>
    /// Adds another column and parameterized value to the row.
    /// </summary>
    /// <param name="column">The column to insert.</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The single-row insert builder.</returns>
    ISingleRowInsertQueryBuilder Value(string column, object? value);

    /// <summary>
    /// Adds returned columns, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    /// <param name="columns">The columns to return.</param>
    /// <returns>A builder for an insert that returns columns.</returns>
    IInsertReturningQueryBuilder Returning(params string[] columns);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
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
    /// <param name="columns">The columns to insert.</param>
    /// <returns>The column-list insert builder.</returns>
    IInsertColumnsQueryBuilder Columns(params string[] columns);

    /// <summary>
    /// Adds a row of values in column order, for example <c>VALUES (@p0, @p1)</c>.
    /// </summary>
    /// <param name="values">The row values in selected column order.</param>
    /// <returns>A builder for the multi-row insert.</returns>
    IMultiRowInsertQueryBuilder Values(params object?[] values);
}

/// <summary>
/// Builds an INSERT with one or more value rows.
/// </summary>
public interface IMultiRowInsertQueryBuilder : IQueryPlanBuilder
{
    /// <summary>Selects a PostgreSQL/SQLite conflict target for each inserted row.</summary>
    /// <param name="columns">The unique-key columns; an empty list is allowed only for DoNothing.</param>
    /// <returns>A conflict-action builder.</returns>
    IInsertConflictQueryBuilder OnConflict(params string[] columns);

    /// <summary>Updates each duplicate row in MySQL/MariaDB without selecting a particular unique key.</summary>
    /// <returns>A builder for the update assignments.</returns>
    IUpsertSetQueryBuilder OnDuplicateKeyUpdate();

    /// <summary>
    /// Adds another row in column order, for example <c>VALUES (@p0), (@p1)</c>.
    /// </summary>
    /// <param name="values">The row values in selected column order.</param>
    /// <returns>The multi-row insert builder.</returns>
    IMultiRowInsertQueryBuilder Values(params object?[] values);

    /// <summary>
    /// Adds returned columns, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    /// <param name="columns">The columns to return.</param>
    /// <returns>A builder for an insert that returns columns.</returns>
    IInsertReturningQueryBuilder Returning(params string[] columns);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Completes an INSERT that returns columns.
/// </summary>
public interface IInsertReturningQueryBuilder : IQueryPlanBuilder
{
    /// <summary>
    /// Adds columns to the RETURNING list.
    /// </summary>
    /// <param name="columns">The columns to return.</param>
    /// <returns>The insert returning builder.</returns>
    IInsertReturningQueryBuilder Returning(params string[] columns);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Starts an INSERT for the table mapped to <typeparamref name="T"/>.
/// </summary>
/// <example><c>INSERT INTO "Users" ("Name") VALUES (@p0)</c>.</example>
/// <typeparam name="T">The model mapped to the destination table.</typeparam>
public interface IInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Inserts serialized JSON into a mapped property.</summary>
    /// <param name="property">The mapped JSON property.</param>
    /// <param name="json">Serialized JSON text; null means SQL NULL.</param>
    /// <returns>The single-row insert builder.</returns>
    ISingleRowInsertQueryBuilder<T> ValueJson(Expression<Func<T, object?>> property, string? json);

    /// <summary>
    /// Adds a property and parameterized value for a single row.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to insert.</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>A builder for the single-row insert.</returns>
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);

    /// <summary>
    /// Adds properties whose values will be read from rows supplied with <c>Values</c>.
    /// </summary>
    /// <param name="properties">The properties whose values will be inserted.</param>
    /// <returns>A builder for adding properties and rows.</returns>
    IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
}

/// <summary>
/// Builds a single-row INSERT from typed property-value pairs.
/// </summary>
/// <typeparam name="T">The model mapped to the destination table.</typeparam>
public interface ISingleRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder
{
    /// <summary>Selects mapped PostgreSQL/SQLite unique-key properties as the conflict target.</summary>
    /// <param name="properties">The target properties; an empty list is allowed only for DoNothing.</param>
    /// <returns>A conflict-action builder.</returns>
    IInsertConflictQueryBuilder<T> OnConflict(params Expression<Func<T, object?>>[] properties);

    /// <summary>Updates on any duplicate key in MySQL/MariaDB.</summary>
    /// <returns>A builder for the mapped update assignments.</returns>
    IUpsertSetQueryBuilder<T> OnDuplicateKeyUpdate();

    /// <summary>Inserts another serialized JSON document into a mapped property.</summary>
    /// <param name="property">The mapped JSON property.</param>
    /// <param name="json">Serialized JSON text; null means SQL NULL.</param>
    /// <returns>The single-row insert builder.</returns>
    ISingleRowInsertQueryBuilder<T> ValueJson(Expression<Func<T, object?>> property, string? json);

    /// <summary>
    /// Adds another property and parameterized value to the row.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property to insert.</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The single-row insert builder.</returns>
    ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value);

    /// <summary>
    /// Adds returned properties, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    /// <param name="properties">The properties whose columns will be returned.</param>
    /// <returns>A builder for an insert that returns columns.</returns>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Collects typed properties before adding rows to an INSERT.
/// </summary>
/// <typeparam name="T">The model mapped to the destination table.</typeparam>
public interface IInsertColumnsQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds properties to the INSERT column list.
    /// </summary>
    /// <param name="properties">The properties whose values will be inserted.</param>
    /// <returns>The column-list insert builder.</returns>
    IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Adds rows using the selected property values, for example <c>VALUES (@p0), (@p1)</c>.
    /// </summary>
    /// <param name="rows">The model instances whose selected values will be inserted.</param>
    /// <returns>A builder for the multi-row insert.</returns>
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);
}

/// <summary>
/// Builds a typed INSERT with one or more value rows.
/// </summary>
/// <typeparam name="T">The model mapped to the destination table.</typeparam>
public interface IMultiRowInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder
{
    /// <summary>Selects mapped PostgreSQL/SQLite unique-key properties as the conflict target.</summary>
    /// <param name="properties">The target properties; an empty list is allowed only for DoNothing.</param>
    /// <returns>A conflict-action builder.</returns>
    IInsertConflictQueryBuilder<T> OnConflict(params Expression<Func<T, object?>>[] properties);

    /// <summary>Updates each duplicate row in MySQL/MariaDB.</summary>
    /// <returns>A builder for the mapped update assignments.</returns>
    IUpsertSetQueryBuilder<T> OnDuplicateKeyUpdate();

    /// <summary>
    /// Adds more rows using the selected property values.
    /// </summary>
    /// <param name="rows">The model instances whose selected values will be inserted.</param>
    /// <returns>The multi-row insert builder.</returns>
    IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows);

    /// <summary>
    /// Adds returned properties, for example <c>RETURNING "Id"</c>, when supported by the dialect.
    /// </summary>
    /// <param name="properties">The properties whose columns will be returned.</param>
    /// <returns>A builder for an insert that returns columns.</returns>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Completes a typed INSERT that returns properties.
/// </summary>
/// <typeparam name="T">The model mapped to the destination table.</typeparam>
public interface IInsertReturningQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder
{
    /// <summary>
    /// Adds properties to the RETURNING list.
    /// </summary>
    /// <param name="properties">The properties whose columns will be returned.</param>
    /// <returns>The insert returning builder.</returns>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Renders the SQL and its parameters.
    /// </summary>
    /// <returns>The rendered query and its parameters.</returns>
    IBuiltQuery Build();
}
