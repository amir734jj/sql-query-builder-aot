// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Expressions;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Builds SELECT queries from mapped model properties.</summary>
/// <typeparam name="T">The root model type.</typeparam>
internal partial class TypedSelectQueryBuilder<T>
{
    /// <inheritdoc />
    public ISelectQueryBuilder<T> Distinct()
    {
        this.builder.Distinct();
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> GroupBy(params Expression<Func<T, object?>>[] properties)
    {
        return this.GroupBy<T>(properties);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> GroupBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var alias = this.GetAlias<TSource>();
        var columns = properties.Select(property =>
            new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), alias)).ToArray();
        this.builder.AddGroupBy(columns);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<TValue>(
        AggregateFunction function,
        Expression<Func<T, TValue>> property,
        string? alias = null)
    {
        return this.Select<T, TValue>(function, property, alias);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        AggregateFunction function, Expression<Func<TSource, TValue>> property, string? alias = null)
    {
        this.builder.AddAggregate(
            function,
            new ColumnReference(
                ModelMetadata<TSource>.GetColumnName(property, this.context.Cache),
                ProjectionSource: typeof(TSource)),
            alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select(AggregateFunction function, string? alias = null)
    {
        this.builder.Select(function, alias: alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<TValue>(Expression<Func<T, TValue>> expression, string alias)
    {
        Guard.NotNull(expression);
        Guard.NotNullOrWhiteSpace(alias);
        var arithmetic = ArithmeticProjection<T>.Parse(expression.Body, expression.Parameters[0], this.context.Cache, this.context.Dialect);
        this.builder.AddExpression(new SqlExpression(null, Alias: alias, Arithmetic: arithmetic));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<TValue>(
        AggregateFunction function,
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value,
        object? upperBound = null)
    {
        return this.Having<T, TValue>(function, property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
            AggregateFunction function,
            Expression<Func<TSource, TValue>> property,
            WhereOperator @operator,
            object? value,
            object? upperBound = null)
    {
        var alias = this.GetAlias<TSource>();
        this.builder.AddHaving(function, new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), alias), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having(
        AggregateFunction function,
        WhereOperator @operator,
        object? value,
        object? upperBound = null)
    {
        this.builder.Having(function, @operator, value, upperBound: upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        return this.Having<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Having<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        var alias = this.GetAlias<TSource>();
        this.builder.AddHaving(
            new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), alias),
            @operator,
            value,
            upperBound);
        return this;
    }
}
