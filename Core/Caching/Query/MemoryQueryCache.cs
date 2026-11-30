// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching.Query;

using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Stores query SQL in a thread-safe, unbounded in-memory cache.</summary>
public sealed class MemoryQueryCache : IQueryCache, IDisposable
{
    private readonly Action<ICacheEntry>? configureEntry;
    private readonly ConcurrentDictionary<string, Lazy<CachedQueryPlan>> initializers = new(StringComparer.Ordinal);
    private readonly IMemoryCache entries;
    private readonly bool disposeEntries;

    /// <summary>Initializes a new instance of the <see cref="MemoryQueryCache"/> class.</summary>
    public MemoryQueryCache()
        : this(new MemoryCacheOptions(), null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="MemoryQueryCache"/> class.</summary>
    /// <param name="cacheOptions">Options controlling the underlying <see cref="MemoryCache"/>.</param>
    /// <param name="configureEntry">Optional entry configuration, such as expiration or eviction priority.</param>
    public MemoryQueryCache(MemoryCacheOptions? cacheOptions = null, Action<ICacheEntry>? configureEntry = null)
    {
        this.configureEntry = configureEntry;
        this.entries = new MemoryCache(cacheOptions ?? new MemoryCacheOptions());
        this.disposeEntries = true;
    }

    /// <summary>Initializes a new instance of the <see cref="MemoryQueryCache"/> class.</summary>
    /// <param name="entries">The caller-owned memory cache.</param>
    /// <param name="configureEntry">Optional entry configuration, such as expiration or eviction priority.</param>
    public MemoryQueryCache(IMemoryCache entries, Action<ICacheEntry>? configureEntry = null)
    {
        Guard.NotNull(entries);
        this.entries = entries;
        this.configureEntry = configureEntry;
    }

    /// <inheritdoc />
    public CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory)
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        var cached = this.entries.Get<Lazy<CachedQueryPlan>>(key);
        if (cached is not null)
        {
            return cached.Value;
        }

        var initializer = this.initializers.GetOrAdd(
            key,
            _ => new Lazy<CachedQueryPlan>(
                () => valueFactory()
                    ?? throw new InvalidOperationException("Cache factories must return a non-null value.")));
        try
        {
            if (this.entries.TryGetValue(key, out Lazy<CachedQueryPlan>? existing) && existing is not null)
            {
                return existing.Value;
            }

            using (var cacheEntry = this.entries.CreateEntry(key))
            {
                this.configureEntry?.Invoke(cacheEntry);
                cacheEntry.Value = initializer;
            }

            return initializer.Value;
        }
        finally
        {
            this.initializers.TryRemove(key, out _);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (this.disposeEntries)
        {
            this.entries.Dispose();
        }
    }
}
