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

    public SelectQueryBuilder(ISqlDialect dialect, IQueryCache cache)
    {
        Guard.NotNull(dialect);
        Guard.NotNull(cache);
        _context = new QueryBuilderContext(dialect, cache);
    }

    public ICreateTableQueryBuilder CreateTable()
    {
        return new StringCreateTableQueryBuilder(_context);
    }

    public ICreateTableQueryBuilder<T> CreateTable<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedCreateTableQueryBuilder<T>(_context);
    }

    public ISelectQueryBuilder CreateSelect()
    {
        return new StringSelectQueryBuilder(_context);
    }

    public ISelectQueryBuilder<T> CreateSelect<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedSelectQueryBuilder<T>(_context);
    }

    public IInsertQueryBuilder CreateInsert()
    {
        return new StringInsertQueryBuilder(_context);
    }

    public IInsertQueryBuilder<T> CreateInsert<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedInsertQueryBuilder<T>(_context);
    }

    public IUpdateQueryBuilder CreateUpdate()
    {
        return new StringUpdateQueryBuilder(_context);
    }

    public IUpdateQueryBuilder<T> CreateUpdate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedUpdateQueryBuilder<T>(_context);
    }

    public IDeleteQueryBuilder CreateDelete()
    {
        return new StringDeleteQueryBuilder(_context);
    }

    public IDeleteQueryBuilder<T> CreateDelete<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedDeleteQueryBuilder<T>(_context);
    }
}
