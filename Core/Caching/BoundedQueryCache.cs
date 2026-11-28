// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching;

using System.Collections.Concurrent;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Utilities;

/// <summary>Provides thread-safe, bounded storage for custom cache eviction strategies.</summary>
/// <remarks>
/// Strategy members are called while the cache lock is held. They must not call back into this cache,
/// retain the key enumeration, or block on other threads using the cache. If a notification throws,
/// the cache change has already occurred and the strategy must maintain its own state accordingly.
/// </remarks>
public abstract class BoundedQueryCache : IQueryCache
{
    private readonly object sync = new();

    private readonly ConcurrentDictionary<string, LinkedListNode<KeyValuePair<string, Lazy<string>>>> entries = new(StringComparer.Ordinal);

    private readonly LinkedList<KeyValuePair<string, Lazy<string>>> order = new();

    private readonly int maxSize;

    /// <summary>Initializes a new instance of the <see cref="BoundedQueryCache"/> class.</summary>
    /// <param name="maxSize">The maximum number of entries; must be positive.</param>
    protected BoundedQueryCache(int maxSize = 10)
    {
        if (maxSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSize), "Cache size must be positive.");
        }

        this.maxSize = maxSize;
    }

    /// <summary>Gets a value indicating whether accessed keys move to the end of the eviction order.</summary>
    protected virtual bool UpdateOrderOnAccess => false;

    /// <inheritdoc />
    public string GetOrAdd(string key, Func<string> valueFactory)
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        Lazy<string> entry;
        lock (this.sync)
        {
            if (this.entries.TryGetValue(key, out var node))
            {
                if (this.UpdateOrderOnAccess)
                {
                    this.order.Remove(node);
                    this.order.AddLast(node);
                }

                this.OnEntryAccessed(key);
                entry = node.Value.Value;
            }
            else
            {
                if (this.entries.Count == this.maxSize)
                {
                    var evictionKey = this.SelectEvictionKey(this.order.Select(static item => item.Key));
                    if (evictionKey is null || !this.entries.TryGetValue(evictionKey, out var evicted))
                    {
                        throw new InvalidOperationException("The eviction strategy must select a cached key.");
                    }

                    if (!this.entries.TryRemove(evictionKey, out _))
                    {
                        throw new InvalidOperationException("The selected cache entry could not be removed.");
                    }

                    this.order.Remove(evicted);
                    this.OnEntryEvicted(evictionKey);
                }

                entry = new Lazy<string>(
                    () => valueFactory() ?? throw new InvalidOperationException("Cache factories must return a non-null value."));
                var added = this.order.AddLast(new KeyValuePair<string, Lazy<string>>(key, entry));
                if (!this.entries.TryAdd(key, added))
                {
                    this.order.Remove(added);
                    throw new InvalidOperationException("The cache key could not be added.");
                }

                this.OnEntryAdded(key);
            }
        }

        return entry.Value;
    }

    /// <summary>Selects a cached key to evict when the cache is full.</summary>
    /// <param name="keys">The current keys in eviction order, from oldest to newest; enumerate only during this call.</param>
    /// <returns>A key currently in the cache.</returns>
    protected abstract string SelectEvictionKey(IEnumerable<string> keys);

    /// <summary>Notifies the strategy that a key was added, before its factory is evaluated.</summary>
    /// <param name="key">The added key.</param>
    protected virtual void OnEntryAdded(string key)
    {
    }

    /// <summary>Notifies the strategy that a cached key was accessed, before its value is evaluated.</summary>
    /// <param name="key">The accessed key.</param>
    protected virtual void OnEntryAccessed(string key)
    {
    }

    /// <summary>Notifies the strategy that a key was evicted.</summary>
    /// <param name="key">The evicted key.</param>
    protected virtual void OnEntryEvicted(string key)
    {
    }
}
