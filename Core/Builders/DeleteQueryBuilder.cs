using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringDeleteQueryBuilder : IDeleteQueryBuilder
{
    private readonly WriteQueryState _state;

    internal StringDeleteQueryBuilder(QueryBuilderContext context)
    {
        _state = new WriteQueryState(context);
    }

    public IDeleteQueryBuilder From(string table)
    {
        _state.SetTable(table);
        return this;
    }

    public IDeleteQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(column, @operator, value, upperBound);
    }

    public IDeleteQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    public IDeleteQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    public IDeleteQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    public IDeleteQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    public IDeleteQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    public IDeleteQueryBuilder AllowAllRows()
    {
        _state.AllowAllRows();
        return this;
    }

    public IBuiltQuery Build()
    {
        return WriteQueryRenderer.Delete(_state.ValidateFilteredWrite(), _state.Conditions.Terms.ToArray(),
            _state.Context.Dialect);
    }
}

internal sealed class TypedDeleteQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IDeleteQueryBuilder<T>
{
    private readonly TypedWriteQueryState<T> _state;

    internal TypedDeleteQueryBuilder(QueryBuilderContext context)
    {
        _state = new TypedWriteQueryState<T>(context);
    }

    public IDeleteQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(property, @operator, value, upperBound);
    }

    public IDeleteQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, false);
        return this;
    }

    public IDeleteQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, true);
        return this;
    }

    public IDeleteQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    public IDeleteQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    public IDeleteQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    public IDeleteQueryBuilder<T> AllowAllRows()
    {
        _state.State.AllowAllRows();
        return this;
    }

    public IBuiltQuery Build()
    {
        return WriteQueryRenderer.Delete(_state.State.ValidateFilteredWrite(), _state.State.Conditions.Terms.ToArray(),
            _state.State.Context.Dialect);
    }
}
