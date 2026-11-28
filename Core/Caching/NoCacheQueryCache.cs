using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Caching;

public sealed class NoCacheQueryCache : IQueryCache
{
    public T GetOrAdd<T>(object key, Func<T> valueFactory) where T : class
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        return valueFactory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.");
    }
}