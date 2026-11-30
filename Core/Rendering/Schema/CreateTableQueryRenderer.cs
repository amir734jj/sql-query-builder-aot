// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Schema;

using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.States.Schema;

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
        Validate(table, dialect);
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

    /// <summary>Validates dialect-specific CREATE TABLE constraints.</summary>
    /// <param name="table">The table definition.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void Validate(CreateTableQueryState table, ISqlDialect dialect)
    {
        var capabilities = dialect as IDialectCapabilities;
        if (capabilities is { SupportsCreateTable: true, RejectsUnprefixedTextKeys: true })
        {
            foreach (var column in table.Columns)
            {
                if ((column.Type != ColumnType.Binary && column is not { Type: ColumnType.Text, Length: null })
                    || (!table.PrimaryKey.Contains(column.Name)
                        && !(capabilities.ValidatesUniqueTextKeys
                            && table.UniqueConstraints.Any(columns => columns.Contains(column.Name)))
                        && !table.ForeignKeys.Any(key => key.Columns.Contains(column.Name))))
                {
                    continue;
                }

                throw new NotSupportedException(
                    $"{capabilities.DisplayName} keys on TEXT or BLOB require an index prefix, which this builder does not support.");
            }
        }
    }
}
