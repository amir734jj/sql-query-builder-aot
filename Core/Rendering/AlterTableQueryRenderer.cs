// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering;

using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;

/// <summary>Renders supported schema operations without querying the database.</summary>
internal static class AlterTableQueryRenderer
{
    /// <summary>Checks native dialect capabilities and added-column requirements.</summary>
    /// <param name="state">The schema operation.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void Validate(AlterTableQueryState state, ISqlDialect dialect)
    {
        if (dialect is not (SqliteDialect or PostgreSqlDialect or MySqlDialect or MariaDbDialect))
        {
            throw new NotSupportedException("ALTER TABLE is supported only by the built-in SQLite, PostgreSQL, MySQL, and MariaDB dialects.");
        }

        if (dialect is SqliteDialect && state.Action is not (
            AlterTableAction.ColumnChange { Add: true } or AlterTableAction.DropColumn
            or AlterTableAction.RenameColumn or AlterTableAction.RenameTable or AlterTableAction.NullabilityChange))
        {
            throw new NotSupportedException("SQLite does not support this ALTER TABLE operation without rebuilding the table.");
        }

        if (dialect is MySqlDialect or MariaDbDialect && state.Action is AlterTableAction.TypeChange or AlterTableAction.NullabilityChange)
        {
            var database = dialect is MariaDbDialect ? "MariaDB" : "MySQL";
            throw new NotSupportedException($"{database} requires ChangeColumn with a complete type and nullability definition.");
        }

        if (state.Action is AlterTableAction.ColumnChange change)
        {
            dialect.GetColumnType(change.Column.Type, change.Column.Length, change.Column.Precision, change.Column.Scale);
            if (dialect is SqliteDialect && !change.Column.Nullable &&
                (!change.Column.HasDefault || change.Column.DefaultValue is null or DBNull))
            {
                throw new InvalidOperationException("SQLite ADD COLUMN NOT NULL requires a non-null literal default.");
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
        return new BuiltQuery("ALTER TABLE " + dialect.QuoteIdentifier(state.Table) + " " + RenderAction(state.Action, dialect), []);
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
                    Columns(foreign.Key.Columns, dialect) + ") REFERENCES " + dialect.QuoteIdentifier(foreign.Key.Table) +
                    " (" + Columns(foreign.Key.ReferencedColumns, dialect) + ")";
            case AlterTableAction.CheckConstraint check:
                return "ADD CONSTRAINT " + dialect.QuoteIdentifier(check.Name) + " CHECK (" + RenderCheck(check.Condition, dialect) + ")";
            case AlterTableAction.DropConstraint drop:
                if (dialect is not (MySqlDialect or MariaDbDialect))
                {
                    return "DROP CONSTRAINT " + dialect.QuoteIdentifier(drop.Name);
                }

                return drop.Type switch
                {
                    TableConstraintType.PrimaryKey => "DROP PRIMARY KEY",
                    TableConstraintType.Unique => "DROP INDEX " + dialect.QuoteIdentifier(drop.Name),
                    TableConstraintType.ForeignKey => "DROP FOREIGN KEY " + dialect.QuoteIdentifier(drop.Name),
                    TableConstraintType.Check => (dialect is MariaDbDialect ? "DROP CONSTRAINT " : "DROP CHECK ") + dialect.QuoteIdentifier(drop.Name),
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
        if (!change.Add && dialect is PostgreSqlDialect)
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
            definition += dialect is SqliteDialect ? " DEFAULT " + literal : " DEFAULT (" + literal + ")";
        }

        return definition;
    }

    private static string RenderCheck(WhereCondition condition, ISqlDialect dialect)
    {
        var sql = dialect.QuoteIdentifier(condition.Expression.Column!.Name) + " " + condition.Keyword;
        if (condition.Values.Length == 0)
        {
            return sql;
        }

        return condition.Operator switch
        {
            WhereOperator.In => sql + " (" + string.Join(", ", condition.Values.Select(dialect.FormatLiteral)) + ")",
            WhereOperator.Between => sql + " " + dialect.FormatLiteral(condition.Values[0]) + " AND " + dialect.FormatLiteral(condition.Values[1]),
            _ => sql + " " + dialect.FormatLiteral(condition.Values[0]),
        };
    }

    private static string Columns(string[] columns, ISqlDialect dialect)
    {
        return string.Join(", ", columns.Select(dialect.QuoteIdentifier));
    }
}
