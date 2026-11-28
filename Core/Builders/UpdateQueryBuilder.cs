using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringUpdateQueryBuilder : IUpdateQueryBuilder, IUpdateSetQueryBuilder,
    IUpdateAssignmentsQueryBuilder, IUpdateReadyQueryBuilder
{
    private readonly WriteQueryState _state;
    private readonly List<(string Column, object? Value)> _assignments = [];

    internal StringUpdateQueryBuilder(QueryBuilderContext context) : this(new WriteQueryState(context)) { }

    internal StringUpdateQueryBuilder(WriteQueryState state)
    {
        _state = state;
    }

    public IUpdateSetQueryBuilder Table(string table)
    {
        _state.SetTable(table);
        return this;
    }

    public IUpdateAssignmentsQueryBuilder Set(string column, object? value)
    {
        if (_state.HasFilterOrAllRows)
        {
            throw new InvalidOperationException("SET assignments cannot be added after the update filter.");
        }

        Guard.NotNullOrWhiteSpace(column);
        if (_assignments.Any(assignment => assignment.Column == column))
        {
            throw new ArgumentException("Duplicate SET columns are not supported.", nameof(column));
        }

        _assignments.Add((column, value));
        return this;
    }

    public IUpdateReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(column, @operator, value, upperBound);
    }

    public IUpdateReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    public IUpdateReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    public IUpdateReadyQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    public IUpdateReadyQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    public IUpdateReadyQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    public IUpdateReadyQueryBuilder AllowAllRows()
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
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> :
    IUpdateQueryBuilder<T>, IUpdateAssignmentsQueryBuilder<T>, IUpdateReadyQueryBuilder<T>
{
    private readonly TypedWriteQueryState<T> _state;
    private readonly StringUpdateQueryBuilder _builder;

    internal TypedUpdateQueryBuilder(QueryBuilderContext context)
    {
        _state = new TypedWriteQueryState<T>(context);
        _builder = new StringUpdateQueryBuilder(_state.State);
    }

    public IUpdateAssignmentsQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        _builder.Set(ModelMetadata<T>.GetColumnName(property, _state.State.Context.Cache), value);
        return this;
    }

    public IUpdateReadyQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(property, @operator, value, upperBound);
    }

    public IUpdateReadyQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, false);
        return this;
    }

    public IUpdateReadyQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _state.Where(property, @operator, value, upperBound, true);
        return this;
    }

    public IUpdateReadyQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    public IUpdateReadyQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, false);
        return this;
    }

    public IUpdateReadyQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        _state.AddGroup(configure, true);
        return this;
    }

    public IUpdateReadyQueryBuilder<T> AllowAllRows()
    {
        _state.State.AllowAllRows();
        return this;
    }

    public IBuiltQuery Build()
    {
        return _builder.Build();
    }
}
