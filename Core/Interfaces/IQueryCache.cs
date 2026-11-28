namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Stores reusable query metadata. Implementations must be thread-safe and preserve the value type associated with each key.
/// </summary>
public interface IQueryCache
{
    /// <summary>
    /// Returns the cached value for the key, or creates and returns a value using <paramref name="valueFactory"/>.
    /// </summary>
    T GetOrAdd<T>(object key, Func<T> valueFactory) where T : class;
}
