// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders;

using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;

/// <summary>Builds a DROP INDEX statement.</summary>
internal sealed class DropIndexQueryBuilder : IDropIndexQueryBuilder
{
    private readonly QueryBuilderContext context;
    private readonly TableName index;
    private TableName? table;
    private bool ifExists;

    /// <summary>Initializes a new instance of the <see cref="DropIndexQueryBuilder"/> class.</summary>
    /// <param name="context">The shared dialect and caches.</param>
    /// <param name="name">The index name.</param>
    /// <param name="schema">The optional index schema.</param>
    internal DropIndexQueryBuilder(QueryBuilderContext context, string name, string? schema = null)
    {
        this.context = context;
        this.index = new TableName(name, schema);
    }

    /// <inheritdoc />
    public IDropIndexQueryBuilder Table(string table, string? schema = null)
    {
        return this.Table(new TableName(table, schema));
    }

    /// <inheritdoc />
    public IDropIndexQueryBuilder IfExists()
    {
        this.ifExists = true;
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        var (index, table) = this.Target();
        return this.context.BuildDropIndex(index, table, this.ifExists);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        var (index, table) = this.Target();
        return this.context.BuildDropIndexPlan(index, table, this.ifExists);
    }

    /// <summary>Selects the mapped table.</summary>
    /// <param name="table">The table mapping.</param>
    /// <returns>The DROP INDEX builder.</returns>
    internal DropIndexQueryBuilder Table(TableName table)
    {
        if (this.table is not null)
        {
            throw new InvalidOperationException("The index table can only be specified once per query.");
        }

        this.table = table;
        return this;
    }

    private (TableName Index, TableName? Table) Target()
    {
        if (this.index.Schema is not null && this.table?.Schema is not null && this.index.Schema != this.table.Schema)
        {
            throw new InvalidOperationException("The index and table schemas must match.");
        }

        var index = new TableName(this.index.Name, this.index.Schema ?? this.table?.Schema);
        var table = this.table is null ? null : new TableName(this.table.Name, this.table.Schema ?? index.Schema);
        return (index, table);
    }
}
