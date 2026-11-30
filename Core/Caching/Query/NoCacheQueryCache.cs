// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching.Query;

using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Calls the factory on every request without storing query SQL.</summary>
public sealed class NoCacheQueryCache : IQueryCache
{
    /// <inheritdoc />
    public CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory)
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        return valueFactory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.");
    }
}
