// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering;

using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

/// <summary>Renders DROP TABLE and DROP INDEX statements.</summary>
internal static class DropQueryRenderer
{
    /// <summary>Validates supported DROP TABLE dialects.</summary>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void ValidateTable(ISqlDialect dialect)
    {
        if (dialect is not (SqliteDialect or PostgreSqlDialect or MySqlDialect or MariaDbDialect))
        {
            throw new NotSupportedException("DROP TABLE is supported only by the built-in SQLite, PostgreSQL, MySQL, and MariaDB dialects.");
        }
    }

    /// <summary>Validates DROP INDEX options for the selected dialect.</summary>
    /// <param name="table">The optional indexed table.</param>
    /// <param name="ifExists">Whether the index may be absent.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void ValidateIndex(TableName? table, bool ifExists, ISqlDialect dialect)
    {
        if (dialect is not (SqliteDialect or PostgreSqlDialect or MySqlDialect or MariaDbDialect))
        {
            throw new NotSupportedException("DROP INDEX is supported only by the built-in SQLite, PostgreSQL, MySQL, and MariaDB dialects.");
        }

        if (dialect is MySqlDialect or MariaDbDialect && table is null)
        {
            throw new InvalidOperationException("MySQL and MariaDB DROP INDEX require the indexed table.");
        }

        if (dialect is MySqlDialect && ifExists)
        {
            throw new NotSupportedException("MySQL does not support DROP INDEX IF EXISTS.");
        }
    }

    /// <summary>Renders a validated DROP TABLE statement.</summary>
    /// <param name="table">The target table.</param>
    /// <param name="ifExists">Whether the table may be absent.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The rendered query.</returns>
    internal static BuiltQuery Table(TableName table, bool ifExists, ISqlDialect dialect)
    {
        return new BuiltQuery("DROP TABLE " + (ifExists ? "IF EXISTS " : string.Empty) + table.Quote(dialect), []);
    }

    /// <summary>Renders a validated DROP INDEX statement.</summary>
    /// <param name="index">The target index.</param>
    /// <param name="table">The optional indexed table.</param>
    /// <param name="ifExists">Whether the index may be absent.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The rendered query.</returns>
    internal static BuiltQuery Index(TableName index, TableName? table, bool ifExists, ISqlDialect dialect)
    {
        var mysql = dialect is MySqlDialect or MariaDbDialect;
        var sql = "DROP INDEX " + (ifExists ? "IF EXISTS " : string.Empty)
            + (mysql ? dialect.QuoteIdentifier(index.Name) : index.Quote(dialect));
        if (mysql)
        {
            sql += " ON " + (table ?? throw new InvalidOperationException("DROP INDEX requires a table.")).Quote(dialect);
        }

        return new BuiltQuery(sql, []);
    }
}
