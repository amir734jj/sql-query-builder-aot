// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching;

using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Utilities;

/// <summary>Calls the factory on every request without storing query SQL.</summary>
public sealed class NoCacheQueryCache : IQueryCache
{
    /// <inheritdoc />
    public string GetOrAdd(string key, Func<string> valueFactory)
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        return valueFactory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.");
    }
}
