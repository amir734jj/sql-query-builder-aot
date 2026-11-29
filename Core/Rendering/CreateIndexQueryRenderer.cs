// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering;

using System.Text;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;

/// <summary>Renders supported CREATE INDEX statements.</summary>
internal static class CreateIndexQueryRenderer
{
    /// <summary>Validates an index definition for the selected dialect.</summary>
    /// <param name="state">The index definition.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void Validate(CreateIndexQueryState state, ISqlDialect dialect)
    {
        if (state.Table is null || state.Columns.Count == 0)
        {
            throw new InvalidOperationException("CREATE INDEX requires a table and at least one column.");
        }

        if (dialect is not (SqliteDialect or PostgreSqlDialect or MySqlDialect or MariaDbDialect))
        {
            throw new NotSupportedException("CREATE INDEX is supported only by the built-in SQLite, PostgreSQL, MySQL, and MariaDB dialects.");
        }

        if (dialect is MySqlDialect && state.IfNotExists)
        {
            throw new NotSupportedException("MySQL does not support CREATE INDEX IF NOT EXISTS.");
        }

        if (dialect is MySqlDialect or MariaDbDialect && state.Conditions.Count != 0)
        {
            throw new NotSupportedException("MySQL and MariaDB do not support partial indexes.");
        }
    }

    /// <summary>Renders a validated index definition.</summary>
    /// <param name="state">The index definition.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The rendered query.</returns>
    internal static BuiltQuery Build(CreateIndexQueryState state, ISqlDialect dialect)
    {
        var target = state.Table ?? throw new InvalidOperationException("CREATE INDEX requires a table.");
        var index = dialect is SqliteDialect && target.Schema is not null
            ? dialect.QuoteIdentifier(target.Schema) + "." + dialect.QuoteIdentifier(state.Name)
            : dialect.QuoteIdentifier(state.Name);
        var table = dialect is SqliteDialect
            ? dialect.QuoteIdentifier(target.Name)
            : target.Quote(dialect);
        var sql = new StringBuilder("CREATE ");
        if (state.Unique)
        {
            sql.Append("UNIQUE ");
        }

        sql.Append("INDEX ");
        if (state.IfNotExists)
        {
            sql.Append("IF NOT EXISTS ");
        }

        sql.Append(index).Append(" ON ").Append(table).Append(" (");
        sql.Append(string.Join(", ", state.Columns.Select(column =>
            dialect.QuoteIdentifier(column.Name) + (column.Direction == SortDirection.Descending ? " DESC" : " ASC"))));
        sql.Append(')');
        for (var indexOfCondition = 0; indexOfCondition < state.Conditions.Count; indexOfCondition++)
        {
            var (or, condition) = state.Conditions[indexOfCondition];
            sql.Append(indexOfCondition == 0 ? " WHERE " : or ? " OR " : " AND ");
            sql.Append(LiteralConditionRenderer.Render(condition, dialect));
        }

        return new BuiltQuery(sql.ToString(), []);
    }
}
