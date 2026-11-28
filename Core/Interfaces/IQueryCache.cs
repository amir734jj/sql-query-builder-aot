namespace SqlQueryBuilderAot.Interfaces;

public interface IQueryCache
{
    // Implementations must be thread-safe and preserve the value type associated with each key.
    T GetOrAdd<T>(object key, Func<T> valueFactory) where T : class;
}
