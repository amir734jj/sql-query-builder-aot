// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching;

using System.Collections.Concurrent;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Utilities;

/// <summary>Stores query SQL in a thread-safe, unbounded in-memory cache.</summary>
public sealed class InMemoryQueryCache : IQueryCache
{
    private readonly ConcurrentDictionary<string, Lazy<string>> entries = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public string GetOrAdd(string key, Func<string> valueFactory)
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        var entry = this.entries.GetOrAdd(
            key,
            static (_, factory) => new Lazy<string>(
                () => factory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.")),
            valueFactory);
        return entry.Value;
    }
}
