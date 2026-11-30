// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Schema;

using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.Models.Schema;

/// <summary>Renders DROP TABLE and DROP INDEX statements.</summary>
internal static class DropQueryRenderer
{
    /// <summary>Validates supported DROP TABLE dialects.</summary>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void ValidateTable(ISqlDialect dialect)
    {
        if (dialect is not IDialectCapabilities { SupportsDropTable: true })
        {
            throw new NotSupportedException("The SQL dialect does not support DROP TABLE.");
        }
    }

    /// <summary>Validates DROP INDEX options for the selected dialect.</summary>
    /// <param name="table">The optional indexed table.</param>
    /// <param name="ifExists">Whether the index may be absent.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void ValidateIndex(TableName? table, bool ifExists, ISqlDialect dialect)
    {
        var capabilities = dialect as IDialectCapabilities;
        if (capabilities is not { SupportsDropIndex: true })
        {
            throw new NotSupportedException("The SQL dialect does not support DROP INDEX.");
        }

        if (capabilities.DropIndexRequiresTable && table is null)
        {
            throw new InvalidOperationException("The SQL dialect requires the indexed table for DROP INDEX.");
        }

        if (!capabilities.SupportsDropIndexIfNotExists && ifExists)
        {
            throw new NotSupportedException("The SQL dialect does not support DROP INDEX IF EXISTS.");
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
        var requiresTable = (dialect as IDialectCapabilities)?.DropIndexRequiresTable == true;
        var sql = "DROP INDEX " + (ifExists ? "IF EXISTS " : string.Empty)
            + (requiresTable ? dialect.QuoteIdentifier(index.Name) : index.Quote(dialect));
        if (requiresTable)
        {
            sql += " ON " + (table ?? throw new InvalidOperationException("DROP INDEX requires a table.")).Quote(dialect);
        }

        return new BuiltQuery(sql, []);
    }
}
