using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringUpdateQueryBuilder : IUpdateQueryBuilder
{
    private readonly WriteQueryState _state;
    private readonly List<(string Column, object? Value)> _assignments = [];

    internal StringUpdateQueryBuilder(QueryBuilderContext context) : this(new WriteQueryState(context)) { }

    internal StringUpdateQueryBuilder(WriteQueryState state)
    {
        _state = state;
    }

    public IUpdateQueryBuilder Table(string table)
    {
        _state.SetTable(table);
        return this;
    }

    public IUpdateQueryBuilder Set(string column, object? value)
    {
        Guard.NotNullOrWhiteSpace(column);
        if (_assignments.Any(assignment => assignment.Column == column))
        {
            throw new ArgumentException("Duplicate SET columns are not supported.", nameof(column));
        }

        _assignments.Add((column, value));
        return this;
    }

    public IUpdateQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(column, @operator, value, upperBound);
    }

    public IUpdateQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    public IUpdateQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    public IUpdateQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    public IUpdateQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    public IUpdateQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    public IUpdateQueryBuilder AllowAllRows()
    {
        _state.AllowAllRows();
        return this;
    }

    public IBuiltQuery Build()
    {
        var table = _state.ValidateFilteredWrite();
        if (_assignments.Count == 0)
        {
            throw new InvalidOperationException("UPDATE requires at least one SET assignment.");
        }

        return WriteQueryRenderer.Update(table, _assignments, _state.Conditions.Terms.ToArray(), _state.Context.Dialect);
    }
}

internal sealed class TypedUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IUpdateQueryBuilder<T>
{
    private readonly TypedWriteQueryState<T> _state;
    private readonly StringUpdateQueryBuilder _builder;

    internal TypedUpdateQueryBuilder(QueryBuilderContext context)
    {
        _state = new TypedWriteQueryState<T>(context);
        _builder = new StringUpdateQueryBuilder(_state.State);
    }

    public IUpdateQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        _builder.Set(ModelMetadata<T>.GetColumnName(property, _state.State.Context.Cache), value);
        return this;
    }

    public IUpdateQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(property, @operator, value, upperBound);
    }

    public IUpdateQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, false);
        return this;
    }

    public IUpdateQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, true);
        return this;
    }

    public IUpdateQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    public IUpdateQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    public IUpdateQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    public IUpdateQueryBuilder<T> AllowAllRows()
    {
        _state.State.AllowAllRows();
        return this;
    }

    public IBuiltQuery Build()
    {
        return _builder.Build();
    }
}
