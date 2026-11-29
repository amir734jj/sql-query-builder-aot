// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering;

using System.Text;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the CreateTableQueryRenderer value.</summary>
internal static class CreateTableQueryRenderer
{
    /// <summary>
    /// Renders a CREATE TABLE statement using the selected dialect.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="table">The table value.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static BuiltQuery Build(CreateTableQueryState table, ISqlDialect dialect)
    {
        if (dialect is MySqlDialect)
        {
            MySqlDialect.ValidateTable(table);
        }
        else if (dialect is MariaDbDialect)
        {
            MySqlDialect.ValidateTable(table, "MariaDB", validateUniqueKeys: false);
        }

        var sql = new StringBuilder("CREATE TABLE ");
        if (table.IfNotExists)
        {
            sql.Append("IF NOT EXISTS ");
        }

        sql.Append(table.Table!.Quote(dialect)).Append(" (");
        for (var index = 0; index < table.Columns.Count; index++)
        {
            if (index > 0)
            {
                sql.Append(", ");
            }

            var column = table.Columns[index];
            var generated = table.GeneratedKey == column.Name;
            sql.Append(dialect.QuoteIdentifier(column.Name)).Append(' ')
                .Append(dialect.GetColumnType(column.Type, column.Length, column.Precision, column.Scale));
            if (generated)
            {
                sql.Append(' ').Append(dialect.AutoIncrementClause);
            }

            if (!column.Nullable || table.PrimaryKey.Contains(column.Name))
            {
                sql.Append(" NOT NULL");
            }

            if (column.HasDefault)
            {
                sql.Append(" DEFAULT (").Append(dialect.FormatLiteral(column.DefaultValue)).Append(')');
            }
        }

        if (table.PrimaryKey.Length > 0 && !(table.GeneratedKey is not null && dialect.AutoIncrementIncludesPrimaryKey))
        {
            sql.Append(", PRIMARY KEY (").AppendJoin(", ", table.PrimaryKey.Select(dialect.QuoteIdentifier)).Append(')');
        }

        foreach (var columns in table.UniqueConstraints)
        {
            sql.Append(", UNIQUE (").AppendJoin(", ", columns.Select(dialect.QuoteIdentifier)).Append(')');
        }

        foreach (var key in table.ForeignKeys)
        {
            sql.Append(", FOREIGN KEY (").AppendJoin(", ", key.Columns.Select(dialect.QuoteIdentifier))
                .Append(") REFERENCES ").Append(key.Table.QuoteReference(dialect, table.Table!)).Append(" (")
                .AppendJoin(", ", key.ReferencedColumns.Select(dialect.QuoteIdentifier)).Append(')');
        }

        return new BuiltQuery(sql.Append(')').ToString(), []);
    }
}
