using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace SqlQueryBuilderAot;

public sealed class SelectQueryBuilder
{
    private readonly QueryBuilderContext _context;

    public SelectQueryBuilder(ISqlDialect dialect, IQueryCache cache, ILogger? logger = null)
    {
        Guard.NotNull(dialect);
        Guard.NotNull(cache);
        _context = new QueryBuilderContext(dialect, cache, logger);
    }

    public ICreateTableQueryBuilder CreateTable() => new StringCreateTableQueryBuilder(_context);

    public ICreateTableQueryBuilder<T> CreateTable<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>() =>
        new TypedCreateTableQueryBuilder<T>(_context);

    public ISelectQueryBuilder CreateSelect() => new StringSelectQueryBuilder(_context);

    public ISelectQueryBuilder<T> CreateSelect<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>() =>
        new TypedSelectQueryBuilder<T>(_context);

    public IInsertQueryBuilder CreateInsert() => new StringInsertQueryBuilder(_context);

    public IInsertQueryBuilder<T> CreateInsert<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>() =>
        new TypedInsertQueryBuilder<T>(_context);

    public IUpdateQueryBuilder CreateUpdate() => new StringUpdateQueryBuilder(_context);

    public IUpdateQueryBuilder<T> CreateUpdate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>() =>
        new TypedUpdateQueryBuilder<T>(_context);

    public IDeleteQueryBuilder CreateDelete() => new StringDeleteQueryBuilder(_context);

    public IDeleteQueryBuilder<T> CreateDelete<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>() =>
        new TypedDeleteQueryBuilder<T>(_context);
}
