// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Untyped.Writes;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Writes;
using SqlQueryBuilderAot.Utilities.Metadata;

/// <summary>Gets or sets the TypedUpdateQueryBuilder value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class TypedUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> :
    IUpdateQueryBuilder<T>, IUpdateAssignmentsQueryBuilder<T>, IUpdateReadyQueryBuilder<T>
{
    private readonly TypedWriteQueryState<T> state;

    private readonly StringUpdateQueryBuilder builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedUpdateQueryBuilder{T}"/> class.
    /// Initializes an UPDATE builder for the mapped model.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal TypedUpdateQueryBuilder(QueryBuilderContext context)
    {
        this.state = new TypedWriteQueryState<T>(context);
        this.builder = new StringUpdateQueryBuilder(this.state.State);
    }

    /// <inheritdoc />
    public IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        this.builder.Set(ModelMetadata<T>.GetColumnName(property, this.state.State.Context.Cache), value);
        return this;
    }

    /// <inheritdoc />
    public IUpdateAssignmentsQueryBuilder<T> SetJson(Expression<Func<T, object?>> property, string? json)
    {
        this.builder.SetJson(ModelMetadata<T>.GetColumnName(property, this.state.State.Context.Cache), json);
        return this;
    }

    /// <inheritdoc />
    public IUpdateAssignmentsQueryBuilder<T> SetJsonPath(Expression<Func<T, object?>> property, string path, string json)
    {
        this.builder.SetJsonPath(ModelMetadata<T>.GetColumnName(property, this.state.State.Context.Cache), path, json);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> WhereJsonText(
        Expression<Func<T, object?>> property, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        this.state.WhereJsonText(property, path, @operator, value, upperBound, or);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> Where(Expression<Func<T, bool>> predicate)
        => this.AndWhere(predicate);

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate)
    {
        this.state.Where(predicate, false);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate)
    {
        this.state.Where(predicate, true);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        return this.AndWhere(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        this.state.Where(property, @operator, value, upperBound, false);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        this.state.Where(property, @operator, value, upperBound, true);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        this.state.AddGroup(configure, false);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        this.state.AddGroup(configure, true);
        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> AllowAllRows()
    {
        this.state.State.AllowAllRows();
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return this.builder.Build();
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.builder.BuildPlan();
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties)
    {
        this.state.AddReturning(properties);
        return this;
    }
}
