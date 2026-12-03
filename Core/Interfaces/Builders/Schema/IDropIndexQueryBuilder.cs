// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Schema;

using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>Builds a DROP INDEX statement.</summary>
public interface IDropIndexQueryBuilder : IQueryPlanBuilder
{
    /// <summary>Specifies the indexed table once per statement. MySQL and MariaDB require it.</summary>
    /// <remarks>Typed factories already set the table. SQLite and PostgreSQL use only its schema; they do not verify index ownership.</remarks>
    /// <param name="table">The literal table name.</param>
    /// <param name="schema">The optional literal schema name.</param>
    /// <returns>The DROP INDEX builder.</returns>
    IDropIndexQueryBuilder Table(string table, string? schema = null);

    /// <summary>Suppresses an error if the index does not exist, when supported.</summary>
    /// <returns>The DROP INDEX builder.</returns>
    IDropIndexQueryBuilder IfExists();

    /// <summary>Renders the statement without executing it.</summary>
    /// <returns>The rendered query.</returns>
    IBuiltQuery Build();
}
