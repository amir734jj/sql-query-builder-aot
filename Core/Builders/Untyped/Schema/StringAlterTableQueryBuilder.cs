// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Schema;
using SqlQueryBuilderAot.Utilities.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Selects a table operation without mutating previous statements.</summary>
/// <param name="context">The shared dialect and caches.</param>
internal sealed class StringAlterTableQueryBuilder(QueryBuilderContext context) :
    IAlterTableQueryBuilder, IAlterTableOperationsQueryBuilder
{
    private TableName? table;

    /// <inheritdoc />
    public IAlterTableOperationsQueryBuilder Table(string table)
    {
        return this.Table(new TableName(table));
    }

    /// <inheritdoc />
    public IAlterTableColumnQueryBuilder AddColumn(string name, ColumnType type, bool nullable = true, int? length = null, int? precision = null, int? scale = null)
    {
        return this.Column(name, type, nullable, length, precision, scale, add: true);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder DropColumn(string name)
    {
        Guard.NotNullOrWhiteSpace(name);
        return this.Ready(new AlterTableAction.DropColumn(name));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder RenameColumn(string name, string newName)
    {
        Guard.NotNullOrWhiteSpace(name);
        Guard.NotNullOrWhiteSpace(newName);
        return this.Ready(new AlterTableAction.RenameColumn(name, newName));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder RenameTable(string newName)
    {
        Guard.NotNullOrWhiteSpace(newName);
        return this.Ready(new AlterTableAction.RenameTable(newName));
    }

    /// <inheritdoc />
    public IAlterTableColumnQueryBuilder ChangeColumn(string name, ColumnType type, bool nullable, int? length = null, int? precision = null, int? scale = null)
    {
        return this.Column(name, type, nullable, length, precision, scale, add: false);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder ChangeColumnType(string name, ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        var column = new ColumnDefinition(name, type, true, length, precision, scale);
        ColumnDefinitionValidator.Validate(column);
        return this.Ready(new AlterTableAction.TypeChange(column));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder SetNullable(string name, bool nullable)
    {
        Guard.NotNullOrWhiteSpace(name);
        return this.Ready(new AlterTableAction.NullabilityChange(name, nullable));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddPrimaryKey(string name, params string[] columns)
    {
        return this.Key(name, TableConstraintType.PrimaryKey, columns);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddUnique(string name, params string[] columns)
    {
        return this.Key(name, TableConstraintType.Unique, columns);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddForeignKey(string name, string[] columns, string referencedTable, params string[] referencedColumns)
    {
        return this.AddForeignKey(name, columns, new TableName(referencedTable), referencedColumns);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddConstraint(string name, string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        Guard.NotNullOrWhiteSpace(name);
        var condition = WhereCondition.Create(new ColumnReference(column), @operator, value, upperBound);
        condition = condition with { Values = condition.Values.Select(item => item is byte[] bytes ? bytes.ToArray() : item).ToArray() };
        return this.Ready(new AlterTableAction.CheckConstraint(name, condition));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder DropConstraint(string name, TableConstraintType type)
    {
        Guard.NotNullOrWhiteSpace(name);
        if (!Enum.IsDefined(typeof(TableConstraintType), type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown constraint type.");
        }

        return this.Ready(new AlterTableAction.DropConstraint(name, type));
    }

    /// <summary>Sets an explicitly mapped table for immutable operations.</summary>
    /// <param name="table">The table mapping.</param>
    /// <returns>The operations builder.</returns>
    internal StringAlterTableQueryBuilder Table(TableName table)
    {
        return new StringAlterTableQueryBuilder(context) { table = table };
    }

    /// <summary>Adds a foreign key to an explicitly mapped table.</summary>
    /// <param name="name">The constraint name.</param>
    /// <param name="columns">The local columns.</param>
    /// <param name="referencedTable">The referenced table mapping.</param>
    /// <param name="referencedColumns">The referenced columns.</param>
    /// <returns>The ready builder.</returns>
    internal IAlterTableReadyQueryBuilder AddForeignKey(string name, string[] columns, TableName referencedTable, params string[] referencedColumns)
    {
        Guard.NotNullOrWhiteSpace(name);
        var local = ConstraintColumns.Validate(columns);
        var references = ConstraintColumns.Validate(referencedColumns);
        if (local.Length != references.Length)
        {
            throw new ArgumentException("Foreign key and referenced column counts must match.", nameof(referencedColumns));
        }

        return this.Ready(new AlterTableAction.ForeignKeyConstraint(name, new ForeignKeyDefinition(local, referencedTable, references)));
    }

    private AlterTableReadyQueryBuilder Column(string name, ColumnType type, bool nullable, int? length, int? precision, int? scale, bool add)
    {
        var column = new ColumnDefinition(name, type, nullable, length, precision, scale);
        ColumnDefinitionValidator.Validate(column);
        return this.Ready(new AlterTableAction.ColumnChange(column, add));
    }

    private AlterTableReadyQueryBuilder Key(string name, TableConstraintType type, string[] columns)
    {
        Guard.NotNullOrWhiteSpace(name);
        return this.Ready(new AlterTableAction.KeyConstraint(name, type, ConstraintColumns.Validate(columns)));
    }

    private AlterTableReadyQueryBuilder Ready(AlterTableAction action)
    {
        return new AlterTableReadyQueryBuilder(context, new AlterTableQueryState(
            this.table ?? throw new InvalidOperationException("ALTER TABLE requires a table."), action));
    }
}
