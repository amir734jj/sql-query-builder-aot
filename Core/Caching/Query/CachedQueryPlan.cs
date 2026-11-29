// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching.Query;

/// <summary>Stores rendered SQL together with its parameter layout.</summary>
/// <param name="Sql">The rendered SQL.</param>
/// <param name="ParameterNames">The parameter names in rendering order.</param>
/// <param name="SqlOffsets">The SQL offsets in rendering order.</param>
public sealed record CachedQueryPlan(string Sql, string[] ParameterNames, int[] SqlOffsets)
{
    /// <summary>Creates a parameterless plan for string-based cache tests and adapters.</summary>
    /// <param name="sql">The rendered SQL.</param>
    public static implicit operator CachedQueryPlan(string sql) => new(sql, [], []);
}
