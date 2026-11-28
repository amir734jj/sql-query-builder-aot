// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Stores SQL strings. Implementations must be thread-safe and compare keys using ordinal string equality.
/// </summary>
public interface IQueryCache
{
    /// <summary>
    /// Returns the cached value for the key, or creates and returns a value using <paramref name="valueFactory"/>.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="valueFactory">The factory used when the key is not cached.</param>
    /// <returns>The existing or newly created cached value.</returns>
    string GetOrAdd(string key, Func<string> valueFactory);
}
