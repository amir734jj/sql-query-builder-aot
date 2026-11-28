using System.Diagnostics.CodeAnalysis;
using SqlQueryBuilderAot.Builders;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot;

public sealed class SelectQueryBuilder
{
    private readonly QueryBuilderContext _context;

    /// <summary>
    /// Creates a query factory using the specified dialect and cache.
    /// </summary>
    public SelectQueryBuilder(ISqlDialect dialect, IQueryCache cache)
    {
        Guard.NotNull(dialect);
        Guard.NotNull(cache);
        _context = new QueryBuilderContext(dialect, cache);
    }

    /// <summary>
    /// Creates a CREATE TABLE builder using the configured dialect and cache.
    /// </summary>
    public ICreateTableQueryBuilder CreateTable()
    {
        return new StringCreateTableQueryBuilder(_context);
    }

    /// <summary>
    /// Creates a CREATE TABLE builder using the configured dialect and cache.
    /// </summary>
    public ICreateTableQueryBuilder<T> CreateTable<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedCreateTableQueryBuilder<T>(_context);
    }

    /// <summary>
    /// Creates a SELECT builder using the configured dialect and cache.
    /// </summary>
    public ISelectQueryBuilder CreateSelect()
    {
        return new StringSelectQueryBuilder(_context);
    }

    /// <summary>
    /// Creates a SELECT builder using the configured dialect and cache.
    /// </summary>
    public ISelectQueryBuilder<T> CreateSelect<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedSelectQueryBuilder<T>(_context);
    }

    /// <summary>
    /// Creates an INSERT builder using the configured dialect and cache.
    /// </summary>
    public IInsertQueryBuilder CreateInsert()
    {
        return new StringInsertQueryBuilder(_context);
    }

    /// <summary>
    /// Creates an INSERT builder using the configured dialect and cache.
    /// </summary>
    public IInsertQueryBuilder<T> CreateInsert<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedInsertQueryBuilder<T>(_context);
    }

    /// <summary>
    /// Creates an UPDATE builder using the configured dialect and cache.
    /// </summary>
    public IUpdateQueryBuilder CreateUpdate()
    {
        return new StringUpdateQueryBuilder(_context);
    }

    /// <summary>
    /// Creates an UPDATE builder using the configured dialect and cache.
    /// </summary>
    public IUpdateQueryBuilder<T> CreateUpdate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedUpdateQueryBuilder<T>(_context);
    }

    /// <summary>
    /// Creates a DELETE builder using the configured dialect and cache.
    /// </summary>
    public IDeleteQueryBuilder CreateDelete()
    {
        return new StringDeleteQueryBuilder(_context);
    }

    /// <summary>
    /// Creates a DELETE builder using the configured dialect and cache.
    /// </summary>
    public IDeleteQueryBuilder<T> CreateDelete<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedDeleteQueryBuilder<T>(_context);
    }
}
