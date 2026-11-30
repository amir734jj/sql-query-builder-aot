// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching.Metadata;

using System.Collections.Concurrent;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>A thread-safe cache for model metadata.</summary>
public sealed class DictionaryMetadataCache : IMetadataCache
{
    private readonly ConcurrentDictionary<string, Lazy<object>> entries = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public T GetOrAdd<T>(string key, Func<T> valueFactory)
        where T : class
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        var entry = this.entries.GetOrAdd(
            key,
            static (_, factory) => new Lazy<object>(
                () => factory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.")),
            valueFactory);
        return entry.Value as T ?? throw new InvalidOperationException("The cache key is already associated with a different value type.");
    }
}
