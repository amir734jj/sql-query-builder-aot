using System.Collections.Concurrent;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Caching;

public sealed class InMemoryQueryCache : IQueryCache
{
    private readonly ConcurrentDictionary<object, Lazy<object>> _entries = new();

    public T GetOrAdd<T>(object key, Func<T> valueFactory) where T : class
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        var entry = _entries.GetOrAdd(key, static (_, factory) => new Lazy<object>(
            () => factory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.")), valueFactory);
        return entry.Value is T value
            ? value
            : throw new InvalidOperationException("The cache key is already associated with a different value type.");
    }
}
