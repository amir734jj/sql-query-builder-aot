// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Caching;

using SqlQueryBuilderAot.Caching.Query;

/// <summary>
/// Stores rendered query plans. Implementations must be thread-safe and compare string keys using ordinal equality.
/// </summary>
public interface IQueryCache
{
    /// <summary>
    /// Returns the cached value for the key, or creates and returns a value using <paramref name="valueFactory"/>.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="valueFactory">The factory used when the key is not cached.</param>
    /// <returns>The existing or newly created cached value.</returns>
    CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory);
}
