// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching;

/// <summary>A bounded, thread-safe cache that evicts the oldest entry.</summary>
public sealed class FifoQueryCache : BoundedQueryCache
{
    /// <summary>Initializes a new instance of the <see cref="FifoQueryCache"/> class.</summary>
    /// <param name="maxSize">The maximum number of entries; must be positive.</param>
    public FifoQueryCache(int maxSize = 10)
        : base(maxSize)
    {
    }

    /// <inheritdoc />
    protected override string SelectEvictionKey(IEnumerable<string> keys)
    {
        return keys.First();
    }
}
