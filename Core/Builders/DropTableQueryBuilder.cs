// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders;

using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;

/// <summary>Builds a DROP TABLE statement.</summary>
/// <param name="context">The shared dialect and caches.</param>
internal sealed class DropTableQueryBuilder(QueryBuilderContext context) : IDropTableQueryBuilder, IDropTableReadyQueryBuilder
{
    private TableName? table;
    private bool ifExists;

    /// <inheritdoc />
    public IDropTableReadyQueryBuilder Table(string table, string? schema = null)
    {
        return this.Table(new TableName(table, schema));
    }

    /// <inheritdoc />
    public IDropTableReadyQueryBuilder IfExists()
    {
        this.ifExists = true;
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return context.BuildDropTable(this.table ?? throw new InvalidOperationException("DROP TABLE requires a table."), this.ifExists);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return context.BuildDropTablePlan(
            this.table ?? throw new InvalidOperationException("DROP TABLE requires a table."),
            this.ifExists);
    }

    /// <summary>Selects the mapped table.</summary>
    /// <param name="table">The table mapping.</param>
    /// <returns>The DROP TABLE builder.</returns>
    internal IDropTableReadyQueryBuilder Table(TableName table)
    {
        if (this.table is not null)
        {
            throw new InvalidOperationException("The table can only be specified once per query.");
        }

        this.table = table;
        return this;
    }
}
