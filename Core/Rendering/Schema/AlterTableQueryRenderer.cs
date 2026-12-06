// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.States.Schema;

/// <summary>Renders supported schema operations without querying the database.</summary>
internal static class AlterTableQueryRenderer
{
    /// <summary>Checks native dialect capabilities and added-column requirements.</summary>
    /// <param name="state">The schema operation.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void Validate(AlterTableQueryState state, ISqlDialect dialect)
    {
        var capabilities = dialect as IDialectCapabilities;
        if (capabilities is not { SupportsAlterTable: true })
        {
            throw new NotSupportedException("The SQL dialect does not support ALTER TABLE.");
        }

        if (capabilities.RequiresFullTableRebuildForAlterations && state.Action is not (
            AlterTableAction.ColumnChange { Add: true } or AlterTableAction.DropColumn
            or AlterTableAction.RenameColumn or AlterTableAction.RenameTable or AlterTableAction.NullabilityChange))
        {
            throw new NotSupportedException("The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.");
        }

        if (!capabilities.SupportsPartialColumnChanges
            && state.Action is AlterTableAction.TypeChange or AlterTableAction.NullabilityChange)
        {
            throw new NotSupportedException(
                $"{capabilities.DisplayName} requires ChangeColumn with a complete type and nullability definition.");
        }

        if (state.Action is AlterTableAction.ColumnChange change)
        {
            dialect.GetColumnType(change.Column.Type, change.Column.Length, change.Column.Precision, change.Column.Scale);
            if (!capabilities.SupportsAddNotNullWithoutDefault && change is { Add: true, Column.Nullable: false } &&
                (!change.Column.HasDefault || change.Column.DefaultValue is null or DBNull))
            {
                throw new InvalidOperationException(
                    "The SQL dialect requires a non-null literal default for added NOT NULL columns.");
            }
        }
        else if (state.Action is AlterTableAction.TypeChange type)
        {
            dialect.GetColumnType(type.Column.Type, type.Column.Length, type.Column.Precision, type.Column.Scale);
        }
    }

    /// <summary>Renders a validated operation with literal values.</summary>
    /// <param name="state">The schema operation.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The rendered statement.</returns>
    internal static BuiltQuery Build(AlterTableQueryState state, ISqlDialect dialect)
    {
        return new BuiltQuery("ALTER TABLE " + state.Table.Quote(dialect) + " " + RenderAction(state.Action, dialect), []);
    }

    private static string RenderAction(AlterTableAction action, ISqlDialect dialect)
    {
        switch (action)
        {
            case AlterTableAction.ColumnChange change:
                return RenderColumn(change, dialect);
            case AlterTableAction.TypeChange type:
                return "ALTER COLUMN " + dialect.QuoteIdentifier(type.Column.Name) + " TYPE " +
                    dialect.GetColumnType(type.Column.Type, type.Column.Length, type.Column.Precision, type.Column.Scale);
            case AlterTableAction.NullabilityChange nullable:
                return "ALTER COLUMN " + dialect.QuoteIdentifier(nullable.Name) + (nullable.Nullable ? " DROP NOT NULL" : " SET NOT NULL");
            case AlterTableAction.DropColumn drop:
                return "DROP COLUMN " + dialect.QuoteIdentifier(drop.Name);
            case AlterTableAction.RenameColumn rename:
                return "RENAME COLUMN " + dialect.QuoteIdentifier(rename.Name) + " TO " + dialect.QuoteIdentifier(rename.NewName);
            case AlterTableAction.RenameTable rename:
                return "RENAME TO " + dialect.QuoteIdentifier(rename.Name);
            case AlterTableAction.KeyConstraint key:
                return "ADD CONSTRAINT " + dialect.QuoteIdentifier(key.Name) +
                    (key.Type == TableConstraintType.PrimaryKey ? " PRIMARY KEY (" : " UNIQUE (") + Columns(key.Columns, dialect) + ")";
            case AlterTableAction.ForeignKeyConstraint foreign:
                return "ADD CONSTRAINT " + dialect.QuoteIdentifier(foreign.Name) + " FOREIGN KEY (" +
                    Columns(foreign.Key.Columns, dialect) + ") REFERENCES " + foreign.Key.Table.Quote(dialect) +
                    " (" + Columns(foreign.Key.ReferencedColumns, dialect) + ")";
            case AlterTableAction.CheckConstraint check:
                return "ADD CONSTRAINT " + dialect.QuoteIdentifier(check.Name) + " CHECK (" + LiteralConditionRenderer.Render(check.Condition, dialect) + ")";
            case AlterTableAction.DropConstraint drop:
                var dropConstraintSyntax = (dialect as IDialectCapabilities)?.DropConstraintSyntax
                    ?? DropConstraintSyntax.Standard;
                if (dropConstraintSyntax == DropConstraintSyntax.Standard)
                {
                    return "DROP CONSTRAINT " + dialect.QuoteIdentifier(drop.Name);
                }

                return drop.Type switch
                {
                    TableConstraintType.PrimaryKey => "DROP PRIMARY KEY",
                    TableConstraintType.Unique => "DROP INDEX " + dialect.QuoteIdentifier(drop.Name),
                    TableConstraintType.ForeignKey => "DROP FOREIGN KEY " + dialect.QuoteIdentifier(drop.Name),
                    TableConstraintType.Check => (dropConstraintSyntax == DropConstraintSyntax.MariaDb
                        ? "DROP CONSTRAINT "
                        : "DROP CHECK ") + dialect.QuoteIdentifier(drop.Name),
                    _ => throw new NotSupportedException("Unknown table constraint type."),
                };
            default:
                throw new NotSupportedException("Unknown ALTER TABLE operation.");
        }
    }

    private static string RenderColumn(AlterTableAction.ColumnChange change, ISqlDialect dialect)
    {
        var column = change.Column;
        var name = dialect.QuoteIdentifier(column.Name);
        var type = dialect.GetColumnType(column.Type, column.Length, column.Precision, column.Scale);
        var capabilities = dialect as IDialectCapabilities;
        if (!change.Add && capabilities?.AlterColumnSyntax == AlterColumnSyntax.PostgreSql)
        {
            var action = "ALTER COLUMN " + name + " TYPE " + type + ", ALTER COLUMN " + name +
                (column.Nullable ? " DROP NOT NULL" : " SET NOT NULL");
            return column.HasDefault ? action + ", ALTER COLUMN " + name + " SET DEFAULT (" + dialect.FormatLiteral(column.DefaultValue) + ")" : action;
        }

        var definition = (change.Add ? "ADD COLUMN " : "MODIFY COLUMN ") + name + " " + type +
            (column.Nullable ? string.Empty : " NOT NULL");
        if (column.HasDefault)
        {
            var literal = dialect.FormatLiteral(column.DefaultValue);
            definition += capabilities?.AlterDefaultOmitsParentheses == true
                ? " DEFAULT " + literal
                : " DEFAULT (" + literal + ")";
        }

        return definition;
    }

    private static string Columns(string[] columns, ISqlDialect dialect)
    {
        return string.Join(", ", columns.Select(dialect.QuoteIdentifier));
    }
}
