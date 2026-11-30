// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;

/// <summary>Describes a validated schema operation.</summary>
internal abstract record AlterTableAction
{
    /// <summary>Adds or redefines a column.</summary>
    /// <param name="Column">The complete column definition.</param>
    /// <param name="Add">Whether the column is new.</param>
    internal sealed record ColumnChange(ColumnDefinition Column, bool Add) : AlterTableAction;

    /// <summary>Changes only a column's type.</summary>
    /// <param name="Column">The type definition.</param>
    internal sealed record TypeChange(ColumnDefinition Column) : AlterTableAction;

    /// <summary>Changes only nullability.</summary>
    /// <param name="Name">The column name.</param>
    /// <param name="Nullable">Whether null values are permitted.</param>
    internal sealed record NullabilityChange(string Name, bool Nullable) : AlterTableAction;

    /// <summary>Removes a column.</summary>
    /// <param name="Name">The column name.</param>
    internal sealed record DropColumn(string Name) : AlterTableAction;

    /// <summary>Renames a column.</summary>
    /// <param name="Name">The existing column name.</param>
    /// <param name="NewName">The new column name.</param>
    internal sealed record RenameColumn(string Name, string NewName) : AlterTableAction;

    /// <summary>Renames a table.</summary>
    /// <param name="Name">The new table name.</param>
    internal sealed record RenameTable(string Name) : AlterTableAction;

    /// <summary>Adds a named primary or unique key.</summary>
    /// <param name="Name">The constraint name.</param>
    /// <param name="Type">The key kind.</param>
    /// <param name="Columns">The key columns.</param>
    internal sealed record KeyConstraint(string Name, TableConstraintType Type, string[] Columns) : AlterTableAction;

    /// <summary>Adds a named foreign key.</summary>
    /// <param name="Name">The constraint name.</param>
    /// <param name="Key">The key definition.</param>
    internal sealed record ForeignKeyConstraint(string Name, ForeignKeyDefinition Key) : AlterTableAction;

    /// <summary>Adds a literal-valued CHECK.</summary>
    /// <param name="Name">The constraint name.</param>
    /// <param name="Condition">The comparison.</param>
    internal sealed record CheckConstraint(string Name, WhereCondition Condition) : AlterTableAction;

    /// <summary>Removes a named constraint.</summary>
    /// <param name="Name">The constraint name.</param>
    /// <param name="Type">The constraint kind.</param>
    internal sealed record DropConstraint(string Name, TableConstraintType Type) : AlterTableAction;
}
