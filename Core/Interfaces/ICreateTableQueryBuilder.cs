using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Starts a CREATE TABLE statement by selecting its table name.
/// </summary>
/// <example><c>CREATE TABLE "Users" ("Id" INTEGER NOT NULL, PRIMARY KEY ("Id"))</c></example>
public interface ICreateTableQueryBuilder
{
    /// <summary>
    /// Specifies the table to create.
    /// </summary>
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
    ICreateTableColumnsQueryBuilder IfNotExists();
    /// <summary>
    /// Defines a column, for example <c>"Name" VARCHAR(100) NOT NULL</c>.
    /// </summary>
    ICreateTableReadyQueryBuilder Column(string name, ColumnType type, bool nullable = true,
        int? length = null, int? precision = null, int? scale = null);
}

/// <summary>
/// Configures and builds a CREATE TABLE statement with at least one column.
/// </summary>
public interface ICreateTableReadyQueryBuilder
{
    /// <summary>
    /// Adds <c>IF NOT EXISTS</c> to the CREATE TABLE statement.
    /// </summary>
    ICreateTableReadyQueryBuilder IfNotExists();
    /// <summary>
    /// Defines another column.
    /// </summary>
    ICreateTableReadyQueryBuilder Column(string name, ColumnType type, bool nullable = true,
        int? length = null, int? precision = null, int? scale = null);
    /// <summary>
    /// Defines the primary key, for example <c>PRIMARY KEY ("Id")</c>.
    /// </summary>
    ICreateTableReadyQueryBuilder PrimaryKey(params string[] columns);
    /// <summary>
    /// Marks a primary-key column as database-generated using the dialect's syntax.
    /// </summary>
    ICreateTableReadyQueryBuilder AutoIncrement(string column);
    /// <summary>
    /// Adds a unique constraint, for example <c>UNIQUE ("Name")</c>.
    /// </summary>
    ICreateTableReadyQueryBuilder Unique(params string[] columns);
    /// <summary>
    /// Sets a column default, for example <c>DEFAULT (0)</c>.
    /// </summary>
    ICreateTableReadyQueryBuilder Default(string column, object? value);
    /// <summary>
    /// Adds a foreign key, for example <c>FOREIGN KEY ("UserId") REFERENCES "Users" ("Id")</c>.
    /// </summary>
    ICreateTableReadyQueryBuilder ForeignKey(string[] columns, string referencedTable, params string[] referencedColumns);
    /// <summary>
    /// Renders the CREATE TABLE statement.
    /// </summary>
    IBuiltQuery Build();
}

/// <summary>
/// Builds a CREATE TABLE statement from the properties mapped on <typeparamref name="T"/>.
/// </summary>
/// <example><c>CREATE TABLE "Users" ("Id" INTEGER NOT NULL, PRIMARY KEY ("Id"))</c></example>
public interface ICreateTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Adds <c>IF NOT EXISTS</c> to the CREATE TABLE statement.
    /// </summary>
    ICreateTableQueryBuilder<T> IfNotExists();
    /// <summary>
    /// Configures the type and options of a mapped property column.
    /// </summary>
    ICreateTableQueryBuilder<T> Column<TValue>(Expression<Func<T, TValue>> property, ColumnType type,
        bool? nullable = null, int? length = null, int? precision = null, int? scale = null);
    /// <summary>
    /// Defines the primary key from mapped properties.
    /// </summary>
    ICreateTableQueryBuilder<T> PrimaryKey(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Marks a primary-key property as database-generated using the dialect's syntax.
    /// </summary>
    ICreateTableQueryBuilder<T> AutoIncrement<TValue>(Expression<Func<T, TValue>> property);
    /// <summary>
    /// Adds a unique constraint on mapped properties.
    /// </summary>
    ICreateTableQueryBuilder<T> Unique(params Expression<Func<T, object?>>[] properties);
    /// <summary>
    /// Sets a property column's default, for example <c>DEFAULT (0)</c>.
    /// </summary>
    ICreateTableQueryBuilder<T> Default<TValue>(Expression<Func<T, TValue>> property, TValue value);
    /// <summary>
    /// Adds a foreign key referencing properties of another mapped table.
    /// </summary>
    ICreateTableQueryBuilder<T> ForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        Expression<Func<T, object?>>[] properties,
        params Expression<Func<TReferenced, object?>>[] referencedProperties);
    /// <summary>
    /// Renders the CREATE TABLE statement.
    /// </summary>
    IBuiltQuery Build();
}
