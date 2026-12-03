// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Plans;

using SqlQueryBuilderAot.Models.Plans;

/// <summary>Transforms an immutable query plan into another query plan.</summary>
public interface IQueryPlanOptimizer
{
    /// <summary>Optimizes a resolved plan without mutating the input.</summary>
    /// <param name="plan">The resolved plan.</param>
    /// <returns>The optimized plan.</returns>
    QueryPlan Optimize(QueryPlan plan);
}
