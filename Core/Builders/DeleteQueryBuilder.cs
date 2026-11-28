using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringDeleteQueryBuilder : IDeleteQueryBuilder, IDeleteReadyQueryBuilder
{
    private readonly WriteQueryState _state;

    /// <summary>
    /// Initializes a name-based DELETE builder.
    /// </summary>
    internal StringDeleteQueryBuilder(QueryBuilderContext context)
    {
        _state = new WriteQueryState(context);
    }

    /// <inheritdoc />
    public IDeleteFilterQueryBuilder From(string table)
    {
        _state.SetTable(table);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder AllowAllRows()
    {
        _state.AllowAllRows();
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return WriteQueryRenderer.Delete(_state.ValidateFilteredWrite(), _state.Conditions.Terms.ToArray(),
            _state.Context.Dialect);
    }
}

internal sealed class TypedDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> :
    IDeleteQueryBuilder<T>, IDeleteReadyQueryBuilder<T>
{
    private readonly TypedWriteQueryState<T> _state;

    /// <summary>
    /// Initializes a DELETE builder for the mapped model.
    /// </summary>
    internal TypedDeleteQueryBuilder(QueryBuilderContext context)
    {
        _state = new TypedWriteQueryState<T>(context);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, false);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, true);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder<T> AllowAllRows()
    {
        _state.State.AllowAllRows();
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return WriteQueryRenderer.Delete(_state.State.ValidateFilteredWrite(), _state.State.Conditions.Terms.ToArray(),
            _state.State.Context.Dialect);
    }
}
