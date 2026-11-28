// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching;

/// <summary>A bounded, thread-safe cache that evicts the least recently used entry.</summary>
public sealed class LruQueryCache : BoundedQueryCache
{
    /// <summary>Initializes a new instance of the <see cref="LruQueryCache"/> class.</summary>
    /// <param name="maxSize">The maximum number of entries; must be positive.</param>
    public LruQueryCache(int maxSize = 10)
        : base(maxSize)
    {
    }

    /// <inheritdoc />
    protected override bool UpdateOrderOnAccess => true;

    /// <inheritdoc />
    protected override string SelectEvictionKey(IEnumerable<string> keys)
    {
        return keys.First();
    }
}
