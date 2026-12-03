// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Schema;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>Starts an ALTER TABLE statement.</summary>
public interface IAlterTableQueryBuilder
{
    /// <summary>Selects the existing table to alter.</summary>
    /// <param name="table">The table name.</param>
    /// <returns>A builder for one schema operation.</returns>
    IAlterTableOperationsQueryBuilder Table(string table);
}

/// <summary>Selects one ALTER TABLE operation; build separate statements for further operations.</summary>
public interface IAlterTableOperationsQueryBuilder
{
    /// <summary>Adds a column. SQLite requires a non-null default for a NOT NULL column.</summary>
    /// <param name="name">The new column name.</param>
    /// <param name="type">The portable column type.</param>
    /// <param name="nullable">Whether null values are permitted.</param>
    /// <param name="length">The optional text length.</param>
    /// <param name="precision">The optional decimal precision.</param>
    /// <param name="scale">The optional decimal scale.</param>
    /// <returns>A column-definition builder.</returns>
    IAlterTableColumnQueryBuilder AddColumn(string name, ColumnType type, bool nullable = true, int? length = null, int? precision = null, int? scale = null);

    /// <summary>Drops an existing column; the database checks schema dependencies.</summary>
    /// <param name="name">The column name.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder DropColumn(string name);

    /// <summary>Renames an existing column.</summary>
    /// <param name="name">The existing column name.</param>
    /// <param name="newName">The new column name.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder RenameColumn(string name, string newName);

    /// <summary>Renames the table.</summary>
    /// <param name="newName">The new table name.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder RenameTable(string newName);

    /// <summary>Changes type and nullability on PostgreSQL or MySQL.</summary>
    /// <remarks>MySQL replaces the column definition: restate defaults with Default. Omitted attributes such as auto-increment, comments, and collation are not preserved.</remarks>
    /// <param name="name">The column name.</param>
    /// <param name="type">The new column type.</param>
    /// <param name="nullable">Whether null values are permitted.</param>
    /// <param name="length">The optional text length.</param>
    /// <param name="precision">The optional decimal precision.</param>
    /// <param name="scale">The optional decimal scale.</param>
    /// <returns>A column-definition builder.</returns>
    IAlterTableColumnQueryBuilder ChangeColumn(string name, ColumnType type, bool nullable, int? length = null, int? precision = null, int? scale = null);

    /// <summary>Changes only a column's type on PostgreSQL, using the database's implicit conversion.</summary>
    /// <param name="name">The column name.</param>
    /// <param name="type">The new column type.</param>
    /// <param name="length">The optional text length.</param>
    /// <param name="precision">The optional decimal precision.</param>
    /// <param name="scale">The optional decimal scale.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder ChangeColumnType(string name, ColumnType type, int? length = null, int? precision = null, int? scale = null);

    /// <summary>Changes only nullability on PostgreSQL or SQLite 3.53.0+; MySQL requires ChangeColumn.</summary>
    /// <param name="name">The column name.</param>
    /// <param name="nullable">Whether null values are permitted.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder SetNullable(string name, bool nullable);

    /// <summary>Adds a named primary key on PostgreSQL or MySQL.</summary>
    /// <param name="name">The constraint name; MySQL names its primary index PRIMARY.</param>
    /// <param name="columns">The key columns in order.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddPrimaryKey(string name, params string[] columns);

    /// <summary>Adds a named unique constraint on PostgreSQL or MySQL.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="columns">The key columns in order.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddUnique(string name, params string[] columns);

    /// <summary>Adds a named foreign key on PostgreSQL or MySQL.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="columns">The local columns in order.</param>
    /// <param name="referencedTable">The referenced table.</param>
    /// <param name="referencedColumns">The corresponding referenced columns.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddForeignKey(string name, string[] columns, string referencedTable, params string[] referencedColumns);

    /// <summary>Adds a named single-column CHECK on PostgreSQL or MySQL 8.0.16+, using literal values, not raw SQL.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="column">The checked column.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value or IN collection.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddConstraint(string name, string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>Drops a named constraint on PostgreSQL or MySQL.</summary>
    /// <remarks>MySQL uses DROP PRIMARY KEY regardless of the supplied primary-key name.</remarks>
    /// <param name="name">The constraint or unique-index name.</param>
    /// <param name="type">The constraint kind, required for MySQL's removal syntax.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder DropConstraint(string name, TableConstraintType type);
}

/// <summary>Renders one ALTER TABLE operation without executing it.</summary>
public interface IAlterTableReadyQueryBuilder : IQueryPlanBuilder
{
    /// <summary>Validates dialect capabilities and renders the statement.</summary>
    /// <returns>The SQL statement, with no query parameters.</returns>
    IBuiltQuery Build();
}

/// <summary>Configures a literal default for an added or changed column.</summary>
public interface IAlterTableColumnQueryBuilder : IAlterTableReadyQueryBuilder
{
    /// <summary>Sets a compatible literal default once per definition, returning a new builder without modifying this one.</summary>
    /// <param name="value">The default value.</param>
    /// <returns>A new column-definition builder.</returns>
    IAlterTableColumnQueryBuilder Default(object? value);
}

/// <summary>Alters one mapped table operation using property selectors; does not infer the live schema.</summary>
/// <typeparam name="T">The model identifying table and column names.</typeparam>
public interface IAlterTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Adds a mapped column.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The mapped property.</param>
    /// <param name="type">The portable column type.</param>
    /// <param name="nullable">Whether null values are permitted.</param>
    /// <param name="length">The optional text length.</param>
    /// <param name="precision">The optional decimal precision.</param>
    /// <param name="scale">The optional decimal scale.</param>
    /// <returns>A column-definition builder.</returns>
    IAlterTableColumnQueryBuilder AddColumn<TValue>(Expression<Func<T, TValue>> property, ColumnType type, bool nullable = true, int? length = null, int? precision = null, int? scale = null);

    /// <summary>Drops a mapped column.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The mapped property.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder DropColumn<TValue>(Expression<Func<T, TValue>> property);

    /// <summary>Renames a mapped column.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The mapped property.</param>
    /// <param name="newName">The new column name.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder RenameColumn<TValue>(Expression<Func<T, TValue>> property, string newName);

    /// <summary>Renames the mapped table.</summary>
    /// <param name="newName">The new table name.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder RenameTable(string newName);

    /// <summary>Changes a mapped column's type and nullability; MySQL replaces omitted column attributes.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The mapped property.</param>
    /// <param name="type">The new column type.</param>
    /// <param name="nullable">Whether null values are permitted.</param>
    /// <param name="length">The optional text length.</param>
    /// <param name="precision">The optional decimal precision.</param>
    /// <param name="scale">The optional decimal scale.</param>
    /// <returns>A column-definition builder.</returns>
    IAlterTableColumnQueryBuilder ChangeColumn<TValue>(Expression<Func<T, TValue>> property, ColumnType type, bool nullable, int? length = null, int? precision = null, int? scale = null);

    /// <summary>Changes only a mapped column's type on PostgreSQL.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The mapped property.</param>
    /// <param name="type">The new column type.</param>
    /// <param name="length">The optional text length.</param>
    /// <param name="precision">The optional decimal precision.</param>
    /// <param name="scale">The optional decimal scale.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder ChangeColumnType<TValue>(Expression<Func<T, TValue>> property, ColumnType type, int? length = null, int? precision = null, int? scale = null);

    /// <summary>Changes only nullability on PostgreSQL or SQLite 3.53.0+.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The mapped property.</param>
    /// <param name="nullable">Whether null values are permitted.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder SetNullable<TValue>(Expression<Func<T, TValue>> property, bool nullable);

    /// <summary>Adds a primary key on mapped properties.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="properties">The key properties in order.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddPrimaryKey(string name, params Expression<Func<T, object?>>[] properties);

    /// <summary>Adds a unique constraint on mapped properties.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="properties">The key properties in order.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddUnique(string name, params Expression<Func<T, object?>>[] properties);

    /// <summary>Adds a foreign key referencing another mapped table.</summary>
    /// <typeparam name="TReferenced">The referenced model.</typeparam>
    /// <param name="name">The constraint name.</param>
    /// <param name="properties">The local key properties in order.</param>
    /// <param name="referencedProperties">The corresponding referenced properties.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        string name, Expression<Func<T, object?>>[] properties, params Expression<Func<TReferenced, object?>>[] referencedProperties);

    /// <summary>Adds a single-column CHECK with literal comparison values.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="name">The constraint name.</param>
    /// <param name="property">The mapped property.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value or IN collection.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder AddConstraint<TValue>(string name, Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>Drops a constraint by name and kind.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="type">The constraint kind.</param>
    /// <returns>A builder for the statement.</returns>
    IAlterTableReadyQueryBuilder DropConstraint(string name, TableConstraintType type);
}
