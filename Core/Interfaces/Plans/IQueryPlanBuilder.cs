// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Plans;

using SqlQueryBuilderAot.Models.Plans;

/// <summary>Represents a completed fluent builder that can produce an immutable query plan.</summary>
public interface IQueryPlanBuilder
{
    /// <summary>Creates the immutable query plan.</summary>
    /// <returns>The resolved query plan.</returns>
    QueryPlan BuildPlan();
}
