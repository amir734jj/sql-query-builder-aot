// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Schema;

using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>Starts a DROP TABLE statement.</summary>
public interface IDropTableQueryBuilder
{
    /// <summary>Selects the table to drop once per statement.</summary>
    /// <param name="table">The literal table name.</param>
    /// <param name="schema">The optional literal schema name.</param>
    /// <returns>The DROP TABLE builder.</returns>
    IDropTableReadyQueryBuilder Table(string table, string? schema = null);
}

/// <summary>Builds a DROP TABLE statement.</summary>
public interface IDropTableReadyQueryBuilder : IQueryPlanBuilder
{
    /// <summary>Suppresses an error if the table does not exist.</summary>
    /// <returns>The DROP TABLE builder.</returns>
    IDropTableReadyQueryBuilder IfExists();

    /// <summary>Renders the statement without executing it.</summary>
    /// <returns>The rendered query.</returns>
    IBuiltQuery Build();
}
