// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Writes;

using SqlQueryBuilderAot.Builders.Untyped.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>
/// Stores the table and filter state shared by write queries.
/// </summary>
internal sealed class WriteQueryState
{
    private TableName? table;

    private bool allowAllRows;

    /// <summary>
    /// Initializes a new instance of the <see cref="WriteQueryState"/> class.
    /// Initializes write state and its condition group.
    /// </summary>
    /// <param name="context">The shared dialect and metadata cache.</param>
    internal WriteQueryState(QueryBuilderContext context)
    {
        this.Context = context;
        this.Conditions = new WhereGroup(context);
    }

    /// <summary>
    /// Gets the shared query context.
    /// </summary>
    internal QueryBuilderContext Context { get; }

    /// <summary>
    /// Gets the write-filter conditions.
    /// </summary>
    internal WhereGroup Conditions { get; }

    /// <summary>Gets the columns returned by the write.</summary>
    internal List<string> Returning { get; } = [];

    /// <summary>
    /// Gets a value indicating whether a filter or explicit all-rows permission is present.
    /// </summary>
    internal bool HasFilterOrAllRows => this.Conditions.Terms.Count > 0 || this.allowAllRows;

    /// <summary>Appends validated returning columns after a filter or all-rows permission.</summary>
    /// <param name="columns">The columns to return.</param>
    internal void AddReturning(string[] columns)
    {
        this.ValidateFilteredWrite();
        ReturningColumns.Add(this.Returning, columns);
    }

    /// <summary>
    /// Sets the target table for the write.
    /// </summary>
    /// <param name="table">The target table name.</param>
    internal void SetTable(string table)
    {
        this.SetTable(new TableName(table));
    }

    /// <summary>Sets an explicitly mapped target table.</summary>
    /// <param name="table">The table mapping.</param>
    internal void SetTable(TableName table)
    {
        if (this.table is not null)
        {
            throw new InvalidOperationException("The write table can only be specified once per query.");
        }

        this.table = table;
    }

    /// <summary>
    /// Explicitly permits a write without row filters.
    /// </summary>
    internal void AllowAllRows()
    {
        this.allowAllRows = true;
    }

    /// <summary>
    /// Returns the target table or throws if none was specified.
    /// </summary>
    /// <returns>The target table name.</returns>
    internal TableName RequireTable()
    {
        return this.table ?? throw new InvalidOperationException("A table must be specified.");
    }

    /// <summary>
    /// Requires a target table and either a filter or explicit all-rows permission.
    /// </summary>
    /// <returns>The validated target table name.</returns>
    internal TableName ValidateFilteredWrite()
    {
        var table = this.RequireTable();
        if (this.Conditions.Terms.Count == 0 && !this.allowAllRows)
        {
            throw new InvalidOperationException("UPDATE and DELETE require a WHERE filter. Call AllowAllRows() to explicitly modify all rows.");
        }

        return table;
    }

    /// <summary>
    /// Configures and adds a write-filter group.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <param name="isOr">Whether to combine the group using OR instead of AND.</param>
    internal void AddGroup(Action<IWhereGroup> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup(this.Context);
        configure(group);
        this.Conditions.AddGroup(group, isOr);
    }
}
