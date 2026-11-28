using SqlQueryBuilderAot.Interfaces;

namespace SqlQueryBuilderAot.States;

internal sealed class QueryBuilderContext(ISqlDialect dialect, IQueryCache cache)
{
    internal ISqlDialect Dialect { get; } = dialect;
    internal IQueryCache Cache { get; } = cache;
}
