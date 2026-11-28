using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class WhereGroup : IWhereGroup
{
    private readonly QueryBuilderContext _context;
    private readonly List<WhereTerm> _terms = [];

    internal WhereGroup(QueryBuilderContext context)
    {
        _context = context;
    }

    internal IReadOnlyList<WhereTerm> Terms
    {
        get { return _terms; }
    }

    public IWhereGroup WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null)
    {
        AddPredicate(ExistsPredicateFactory.Compare(
            new ColumnReference(leftColumn, leftAlias), @operator, new ColumnReference(rightColumn, rightAlias)));
        return this;
    }

    public IWhereGroup WhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, false);
    }

    public IWhereGroup OrWhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, true);
    }

    public IWhereGroup WhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, false);
    }

    public IWhereGroup OrWhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, true);
    }

    private IWhereGroup AddExists(Action<ISelectQueryBuilder> configure, bool negated, bool isOr)
    {
        AddPredicate(ExistsPredicateFactory.Create(configure, negated, _context), isOr);
        return this;
    }

    public IWhereGroup Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(column, @operator, value, upperBound);
    }

    public IWhereGroup AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        AddCondition(new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    public IWhereGroup OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        AddCondition(new ColumnReference(column), @operator, value, upperBound, true);
        return this;
    }

    public IWhereGroup Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    public IWhereGroup AndWhere(Action<IWhereGroup> configure)
    {
        return ConfigureGroup(configure, false);
    }

    public IWhereGroup OrWhere(Action<IWhereGroup> configure)
    {
        return ConfigureGroup(configure, true);
    }

    internal void AddCondition(ColumnReference column, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        _terms.Add(new WhereTerm(isOr, WhereCondition.Create(column, @operator, value, upperBound)));
    }

    internal void AddPredicate(WherePredicate predicate, bool isOr = false)
    {
        _terms.Add(new WhereTerm(isOr, predicate));
    }

    internal void AddGroup(WhereGroup group, bool isOr)
    {
        if (group.Terms.Count == 0)
        {
            throw new ArgumentException("A WHERE group must contain at least one condition.", nameof(group));
        }

        _terms.Add(new WhereTerm(isOr, new WherePredicateGroup(group.Terms.ToArray())));
    }

    private IWhereGroup ConfigureGroup(Action<IWhereGroup> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup(_context);
        configure(group);
        AddGroup(group, isOr);
        return this;
    }
}

internal sealed class WhereGroup<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IWhereGroup<T>
{
    private readonly QueryBuilderContext _context;
    private readonly Func<Type, string> _getAlias;

    internal WhereGroup(QueryBuilderContext context, Func<Type, string> getAlias)
    {
        _context = context;
        _getAlias = getAlias;
        Conditions = new WhereGroup(context);
    }

    internal WhereGroup Conditions { get; }

    public IWhereGroup<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, false);
    }

    public IWhereGroup<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, true);
    }

    public IWhereGroup<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, false);
    }

    public IWhereGroup<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, true);
    }

    private IWhereGroup<T> AddExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on, bool negated, bool isOr)
    {
        Conditions.AddPredicate(ExistsPredicateFactory.Create(configure, on, _getAlias, negated, _context), isOr);
        return this;
    }

    public IWhereGroup<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<T, TValue>(property, @operator, value, upperBound);
    }

    public IWhereGroup<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AddCondition(property, @operator, value, upperBound, false);
    }

    public IWhereGroup<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<T, TValue>(property, @operator, value, upperBound);
    }

    public IWhereGroup<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<TSource, TValue>(property, @operator, value, upperBound);
    }

    public IWhereGroup<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return OrWhere<T, TValue>(property, @operator, value, upperBound);
    }

    public IWhereGroup<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AddCondition(property, @operator, value, upperBound, true);
    }

    public IWhereGroup<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    public IWhereGroup<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        return ConfigureGroup(configure, false);
    }

    public IWhereGroup<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        return ConfigureGroup(configure, true);
    }

    private IWhereGroup<T> AddCondition<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value, object? upperBound, bool isOr)
    {
        var alias = _getAlias(typeof(TSource));
        Conditions.AddCondition(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), @operator, value, upperBound, isOr);
        return this;
    }

    private IWhereGroup<T> ConfigureGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup<T>(_context, _getAlias);
        configure(group);
        Conditions.AddGroup(group.Conditions, isOr);
        return this;
    }
}
