using Microsoft.Extensions.Logging;

namespace SqlQueryBuilderAot;

internal sealed class QueryBuilderContext(ISqlDialect dialect, IQueryCache cache, ILogger? logger)
{
    internal ISqlDialect Dialect { get; } = dialect;
    internal IQueryCache Cache { get; } = cache;

    internal IBuiltQuery Build(string operation, Func<IBuiltQuery> build)
    {
        try
        {
            return build();
        }
        catch (Exception error)
        {
            logger?.LogError("Failed to build {Operation} SQL. Error type: {ErrorType}.", operation, error.GetType().Name);
            throw;
        }
    }
}
