// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Writes;

/// <summary>Gets or sets the TypedDeleteQueryBuilder value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class TypedDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> :
    IDeleteQueryBuilder<T>, IDeleteReadyQueryBuilder<T>
{
    /// <summary>Gets or sets the field value.</summary>
    private readonly TypedWriteQueryState<T> state;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedDeleteQueryBuilder{T}"/> class.
    /// Initializes a DELETE builder for the mapped model.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal TypedDeleteQueryBuilder(QueryBuilderContext context)
    {
        this.state = new TypedWriteQueryState<T>(context);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> WhereJsonText(
        Expression<Func<T, object?>> property, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        this.state.WhereJsonText(property, path, @operator, value, upperBound, or);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> Where(Expression<Func<T, bool>> predicate)
        => this.AndWhere(predicate);

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate)
    {
        this.state.Where(predicate, false);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate)
    {
        this.state.Where(predicate, true);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        return this.AndWhere(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    /// <param name="property">The property value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        this.state.Where(property, @operator, value, upperBound, false);
        return this;
    }

    /// <inheritdoc />
    /// <param name="property">The property value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
    {
        this.state.Where(property, @operator, value, upperBound, true);
        return this;
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        this.state.AddGroup(configure, false);
        return this;
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        this.state.AddGroup(configure, true);
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder<T> AllowAllRows()
    {
        this.state.State.AllowAllRows();
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IBuiltQuery Build()
    {
        return this.state.State.Context.BuildDelete(
            this.state.State.ValidateFilteredWrite(),
            this.state.State.Conditions.Terms.ToArray(),
            this.state.State.Returning);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.state.State.Context.BuildDeletePlan(
            this.state.State.ValidateFilteredWrite(),
            this.state.State.Conditions.Terms.ToArray(),
            this.state.State.Returning);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties)
    {
        this.state.AddReturning(properties);
        return this;
    }
}
