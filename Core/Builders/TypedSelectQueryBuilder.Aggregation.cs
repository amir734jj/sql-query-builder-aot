using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed partial class TypedSelectQueryBuilder<T>
{
    public ISelectQueryBuilder<T> Distinct()
    {
        _builder.Distinct();
        return this;
    }

    public ISelectQueryBuilder<T> GroupBy(params Expression<Func<T, object?>>[] properties)
    {
        return GroupBy<T>(properties);
    }

    public ISelectQueryBuilder<T> GroupBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var alias = GetAlias<TSource>();
        var columns = properties.Select(property =>
            new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias)).ToArray();
        _builder.AddGroupBy(columns);
        return this;
    }

    public ISelectQueryBuilder<T> SelectAggregate<TValue>(AggregateFunction function,
        Expression<Func<T, TValue>> property, string? alias = null)
    {
        return SelectAggregate<T, TValue>(function, property, alias);
    }

    public ISelectQueryBuilder<T> SelectAggregate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property, string? alias = null)
    {
        var aliasName = GetAlias<TSource>();
        _builder.AddAggregate(function, new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), aliasName), alias);
        return this;
    }

    public ISelectQueryBuilder<T> SelectCount(string? alias = null)
    {
        _builder.SelectCount(alias);
        return this;
    }

    public ISelectQueryBuilder<T> Having<TValue>(AggregateFunction function, Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null)
    {
        return Having<T, TValue>(function, property, @operator, value, upperBound);
    }

    public ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null)
    {
        var alias = GetAlias<TSource>();
        _builder.AddHaving(function, new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), @operator, value, upperBound);
        return this;
    }

    public ISelectQueryBuilder<T> HavingCount(WhereOperator @operator, object? value, object? upperBound = null)
    {
        _builder.HavingCount(@operator, value, upperBound);
        return this;
    }
}
