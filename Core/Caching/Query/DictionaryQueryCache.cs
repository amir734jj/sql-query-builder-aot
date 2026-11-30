// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching.Query;

using System.Collections.Concurrent;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Stores rendered query plans in a thread-safe concurrent dictionary.</summary>
public sealed class DictionaryQueryCache : IQueryCache
{
    private readonly ConcurrentDictionary<string, Lazy<CachedQueryPlan>> entries = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory)
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        var entry = this.entries.GetOrAdd(
            key,
            static (_, factory) => new Lazy<CachedQueryPlan>(
                () => factory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.")),
            valueFactory);
        return entry.Value;
    }
}
