// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Caching;

/// <summary>Stores reusable model metadata by ordinal string key.</summary>
public interface IMetadataCache
{
    /// <summary>Returns a cached metadata value or creates it with the supplied factory.</summary>
    /// <typeparam name="T">The metadata value type.</typeparam>
    /// <param name="key">The metadata cache key.</param>
    /// <param name="valueFactory">The factory used when the key is not cached.</param>
    /// <returns>The existing or newly created metadata value.</returns>
    T GetOrAdd<T>(string key, Func<T> valueFactory)
        where T : class;
}
