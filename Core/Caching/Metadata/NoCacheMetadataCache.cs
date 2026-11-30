// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Caching.Metadata;

using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Calls the metadata factory on every request without retaining model metadata.</summary>
public sealed class NoCacheMetadataCache : IMetadataCache
{
    /// <inheritdoc />
    public T GetOrAdd<T>(string key, Func<T> valueFactory)
        where T : class
    {
        Guard.NotNull(key);
        Guard.NotNull(valueFactory);
        return valueFactory() ?? throw new InvalidOperationException("Cache factories must return a non-null value.");
    }
}
