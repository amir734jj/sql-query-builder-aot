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

    /// <summary>
    /// Initializes a condition group with the shared query context.
    /// </summary>
    internal WhereGroup(QueryBuilderContext context)
    {
        _context = context;
    }

    internal IReadOnlyList<WhereTerm> Terms => _terms;

    /// <inheritdoc />
    public IWhereGroup WhereSubquery(string column, WhereOperator @operator, Action<ISelectQueryBuilder> configure, bool or = false)
    {
        Guard.NotNullOrWhiteSpace(column);
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, _context));
        AddPredicate(new WhereSubqueryPredicate(new ColumnReference(column), keyword, source), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereInSubquery(string column, Action<ISelectQueryBuilder> configure, bool negated = false, bool or = false)
    {
        Guard.NotNullOrWhiteSpace(column);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, _context));
        AddPredicate(new WhereSubqueryPredicate(new ColumnReference(column), negated ? "NOT IN" : "IN", source), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null)
    {
        AddPredicate(ExistsPredicateFactory.Compare(
            new ColumnReference(leftColumn, leftAlias), @operator, new ColumnReference(rightColumn, rightAlias)));
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, false);
    }

    /// <inheritdoc />
    public IWhereGroup OrWhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, true);
    }

    /// <inheritdoc />
    public IWhereGroup WhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, false);
    }

    /// <inheritdoc />
    public IWhereGroup OrWhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, true);
    }

    /// <summary>
    /// Adds an EXISTS or NOT EXISTS predicate to the group.
    /// </summary>
    private IWhereGroup AddExists(Action<ISelectQueryBuilder> configure, bool negated, bool isOr)
    {
        AddPredicate(ExistsPredicateFactory.Create(configure, negated, _context), isOr);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AndWhere(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        AddCondition(new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        AddCondition(new ColumnReference(column), @operator, value, upperBound, true);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    /// <inheritdoc />
    public IWhereGroup AndWhere(Action<IWhereGroup> configure)
    {
        return ConfigureGroup(configure, false);
    }

    /// <inheritdoc />
    public IWhereGroup OrWhere(Action<IWhereGroup> configure)
    {
        return ConfigureGroup(configure, true);
    }

    /// <summary>
    /// Adds a column condition to the group.
    /// </summary>
    internal void AddCondition(ColumnReference column, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        _terms.Add(new WhereTerm(isOr, WhereCondition.Create(column, @operator, value, upperBound)));
    }

    /// <summary>
    /// Adds a predicate to the group with the specified logical connector.
    /// </summary>
    internal void AddPredicate(WherePredicate predicate, bool isOr = false)
    {
        _terms.Add(new WhereTerm(isOr, predicate));
    }

    /// <summary>
    /// Adds a nonempty nested condition group.
    /// </summary>
    internal void AddGroup(WhereGroup group, bool isOr)
    {
        if (group.Terms.Count == 0)
        {
            throw new ArgumentException("A WHERE group must contain at least one condition.", nameof(group));
        }

        _terms.Add(new WhereTerm(isOr, new WherePredicateGroup(group.Terms.ToArray())));
    }

    /// <summary>
    /// Configures and adds a nested condition group.
    /// </summary>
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

    /// <summary>
    /// Initializes a condition group with the shared query context.
    /// </summary>
    internal WhereGroup(QueryBuilderContext context, Func<Type, string> getAlias)
    {
        _context = context;
        _getAlias = getAlias;
        Conditions = new WhereGroup(context);
    }

    internal WhereGroup Conditions { get; }

    /// <inheritdoc />
    public IWhereGroup<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Expression<Func<T, object?>> property, WhereOperator @operator, Action<ISelectQueryBuilder<TInner>> configure,
        Expression<Func<T, TInner, bool>>? on = null, bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, _context.Cache), _getAlias(typeof(T)));
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, _getAlias, false, _context).Query);
        Conditions.AddPredicate(new WhereSubqueryPredicate(column, keyword, source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Expression<Func<T, object?>> property, Action<ISelectQueryBuilder<TInner>> configure,
        Expression<Func<T, TInner, bool>>? on = null, bool negated = false, bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, _context.Cache), _getAlias(typeof(T)));
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, _getAlias, false, _context).Query);
        Conditions.AddPredicate(new WhereSubqueryPredicate(column, negated ? "NOT IN" : "IN", source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, true);
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, true);
    }

    /// <summary>
    /// Adds an EXISTS or NOT EXISTS predicate to the group.
    /// </summary>
    private IWhereGroup<T> AddExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on, bool negated, bool isOr)
    {
        Conditions.AddPredicate(ExistsPredicateFactory.Create(configure, on, _getAlias, negated, _context), isOr);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AddCondition(property, @operator, value, upperBound, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<TSource, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return OrWhere<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return AddCondition(property, @operator, value, upperBound, true);
    }

    /// <inheritdoc />
    public IWhereGroup<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        return ConfigureGroup(configure, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        return ConfigureGroup(configure, true);
    }

    /// <summary>
    /// Adds a column condition to the group.
    /// </summary>
    private IWhereGroup<T> AddCondition<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value, object? upperBound, bool isOr)
    {
        var alias = _getAlias(typeof(TSource));
        Conditions.AddCondition(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), @operator, value, upperBound, isOr);
        return this;
    }

    /// <summary>
    /// Configures and adds a nested condition group.
    /// </summary>
    private IWhereGroup<T> ConfigureGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup<T>(_context, _getAlias);
        configure(group);
        Conditions.AddGroup(group.Conditions, isOr);
        return this;
    }
}
