// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Schema;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>
/// Starts a CREATE TABLE statement by selecting its table name.
/// </summary>
/// <example><c>CREATE TABLE "Users" ("Id" INTEGER NOT NULL, PRIMARY KEY ("Id"))</c>.</example>
public interface ICreateTableQueryBuilder
{
    /// <summary>
    /// Specifies the table to create once per statement.
    /// </summary>
    /// <param name="table">The name of the table to create.</param>
    /// <returns>A builder for defining columns.</returns>
    ICreateTableColumnsQueryBuilder Table(string table);
}

/// <summary>
/// Configures a CREATE TABLE statement before its first column is added.
/// </summary>
public interface ICreateTableColumnsQueryBuilder
{
    /// <summary>
    /// Adds <c>IF NOT EXISTS</c> to the CREATE TABLE statement.
    /// </summary>
    /// <returns>The column-definition builder.</returns>
    ICreateTableColumnsQueryBuilder IfNotExists();

    /// <summary>
    /// Defines a column, for example <c>"Name" VARCHAR(100) NOT NULL</c>.
    /// </summary>
    /// <param name="name">The column name.</param>
    /// <param name="type">The portable SQL column type.</param>
    /// <param name="nullable">Whether the column permits null values.</param>
    /// <param name="length">The optional maximum length.</param>
    /// <param name="precision">The optional numeric precision.</param>
    /// <param name="scale">The optional numeric scale.</param>
    /// <returns>A builder for completing the table definition.</returns>
    ICreateTableReadyQueryBuilder Column(
        string name,
        ColumnType type,
        bool nullable = true,
        int? length = null,
        int? precision = null,
        int? scale = null);
}

/// <summary>
/// Configures and builds a CREATE TABLE statement with at least one column.
/// </summary>
public interface ICreateTableReadyQueryBuilder : IQueryPlanBuilder
{
    /// <summary>
    /// Adds <c>IF NOT EXISTS</c> to the CREATE TABLE statement.
    /// </summary>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder IfNotExists();

    /// <summary>
    /// Defines another column.
    /// </summary>
    /// <param name="name">The column name.</param>
    /// <param name="type">The portable SQL column type.</param>
    /// <param name="nullable">Whether the column permits null values.</param>
    /// <param name="length">The optional maximum length.</param>
    /// <param name="precision">The optional numeric precision.</param>
    /// <param name="scale">The optional numeric scale.</param>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder Column(
        string name,
        ColumnType type,
        bool nullable = true,
        int? length = null,
        int? precision = null,
        int? scale = null);

    /// <summary>
    /// Defines the primary key once per table, for example <c>PRIMARY KEY ("Id")</c>.
    /// </summary>
    /// <param name="columns">The primary-key columns, in key order.</param>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder PrimaryKey(params string[] columns);

    /// <summary>
    /// Marks one primary-key column as database-generated. Can only be specified once per table.
    /// </summary>
    /// <param name="column">The primary-key column to generate.</param>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder AutoIncrement(string column);

    /// <summary>
    /// Adds a unique constraint, for example <c>UNIQUE ("Name")</c>.
    /// </summary>
    /// <param name="columns">The columns covered by the constraint.</param>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder Unique(params string[] columns);

    /// <summary>
    /// Sets a column default once per column, for example <c>DEFAULT (0)</c>.
    /// </summary>
    /// <param name="column">The column whose default is set.</param>
    /// <param name="value">The default value.</param>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder Default(string column, object? value);

    /// <summary>
    /// Adds a foreign key, for example <c>FOREIGN KEY ("UserId") REFERENCES "Users" ("Id")</c>.
    /// </summary>
    /// <param name="columns">The local foreign-key columns.</param>
    /// <param name="referencedTable">The referenced table.</param>
    /// <param name="referencedColumns">The corresponding referenced columns.</param>
    /// <returns>The table-definition builder.</returns>
    ICreateTableReadyQueryBuilder ForeignKey(string[] columns, string referencedTable, params string[] referencedColumns);

    /// <summary>
    /// Renders the CREATE TABLE statement.
    /// </summary>
    /// <returns>The rendered CREATE TABLE query.</returns>
    IBuiltQuery Build();
}

/// <summary>
/// Builds a CREATE TABLE statement with explicitly defined columns and constraints.
/// </summary>
/// <example><c>CREATE TABLE "Users" ("Id" INTEGER NOT NULL, PRIMARY KEY ("Id"))</c>.</example>
/// <typeparam name="T">The model used to identify the table and columns.</typeparam>
public interface ICreateTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder
{
    /// <summary>
    /// Adds <c>IF NOT EXISTS</c> to the CREATE TABLE statement.
    /// </summary>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> IfNotExists();

    /// <summary>
    /// Defines a column for a mapped property.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property whose column is configured.</param>
    /// <param name="type">The portable SQL column type.</param>
    /// <param name="nullable">Whether the column permits null values.</param>
    /// <param name="length">The optional maximum length.</param>
    /// <param name="precision">The optional numeric precision.</param>
    /// <param name="scale">The optional numeric scale.</param>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> Column<TValue>(
        Expression<Func<T, TValue>> property,
        ColumnType type,
        bool nullable = true,
        int? length = null,
        int? precision = null,
        int? scale = null);

    /// <summary>
    /// Defines the primary key from mapped properties once per table.
    /// </summary>
    /// <param name="properties">The primary-key properties, in key order.</param>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> PrimaryKey(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Marks one primary-key property as database-generated. Can only be specified once per table.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the primary-key property to generate.</param>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> AutoIncrement<TValue>(Expression<Func<T, TValue>> property);

    /// <summary>
    /// Adds a unique constraint on mapped properties.
    /// </summary>
    /// <param name="properties">The properties covered by the constraint.</param>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> Unique(params Expression<Func<T, object?>>[] properties);

    /// <summary>
    /// Sets a property column's default once per column, for example <c>DEFAULT (0)</c>.
    /// </summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the property whose column default is set.</param>
    /// <param name="value">The default value.</param>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> Default<TValue>(Expression<Func<T, TValue>> property, TValue value);

    /// <summary>
    /// Adds a foreign key referencing properties of another mapped table.
    /// </summary>
    /// <typeparam name="TReferenced">The model mapped to the referenced table.</typeparam>
    /// <param name="properties">The local foreign-key properties.</param>
    /// <param name="referencedProperties">The corresponding properties of the referenced model.</param>
    /// <returns>The typed table-definition builder.</returns>
    ICreateTableQueryBuilder<T> ForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        Expression<Func<T, object?>>[] properties,
        params Expression<Func<TReferenced, object?>>[] referencedProperties);

    /// <summary>
    /// Renders the CREATE TABLE statement.
    /// </summary>
    /// <returns>The rendered CREATE TABLE query.</returns>
    IBuiltQuery Build();
}
