using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed partial class TypedSelectQueryBuilder<T>
{
    /// <inheritdoc />
    public ISelectQueryBuilder<T> Distinct()
    {
        _builder.Distinct();
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> GroupBy(params Expression<Func<T, object?>>[] properties)
    {
        return GroupBy<T>(properties);
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<TValue>(AggregateFunction function,
        Expression<Func<T, TValue>> property, string? alias = null)
    {
        return Select<T, TValue>(function, property, alias);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property, string? alias = null)
    {
        _builder.AddAggregate(function, new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache),
            ProjectionSource: typeof(TSource)), alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select(AggregateFunction function, string? alias = null)
    {
        _builder.Select(function, alias: alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<TValue>(Expression<Func<T, TValue>> expression, string alias)
    {
        Guard.NotNull(expression);
        Guard.NotNullOrWhiteSpace(alias);
        var arithmetic = ArithmeticProjection<T>.Parse(expression.Body, expression.Parameters[0], _context.Cache, _context.Dialect);
        _builder.AddExpression(new SqlExpression(null, Alias: alias, Arithmetic: arithmetic));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<TValue>(AggregateFunction function, Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null)
    {
        return Having<T, TValue>(function, property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound = null)
    {
        var alias = GetAlias<TSource>();
        _builder.AddHaving(function, new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having(AggregateFunction function, WhereOperator @operator, object? value,
        object? upperBound = null)
    {
        _builder.Having(function, @operator, value, upperBound: upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Having<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        var alias = GetAlias<TSource>();
        _builder.AddHaving(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias),
            @operator, value, upperBound);
        return this;
    }
}
