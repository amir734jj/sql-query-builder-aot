using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed partial class TypedSelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : ISelectQueryBuilder<T>
{
    private readonly QueryBuilderContext _context;
    private readonly StringSelectQueryBuilder _builder;
    private readonly Dictionary<Type, string> _aliases;
    private readonly string _aliasPrefix;

    /// <summary>
    /// Initializes a typed SELECT builder and its root model alias.
    /// </summary>
    internal TypedSelectQueryBuilder(QueryBuilderContext context, string alias = "t0")
    {
        _context = context;
        _builder = new StringSelectQueryBuilder(context);
        _aliases = new Dictionary<Type, string> { [typeof(T)] = alias };
        _aliasPrefix = alias[..^1];
        _builder.SetTable(ModelMetadata<T>.GetTableName(context.Cache), alias);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> FromSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure)
    {
        var source = SubqueryFactory.NamedColumns(SubqueryFactory.Create(configure, _context));
        _builder.SetSource(source, GetAlias<T>());
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, string alias, Expression<Func<T, TInner, bool>>? on = null)
    {
        Guard.NotNullOrWhiteSpace(alias);
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, GetAlias, false, _context).Query);
        _builder.AddExpression(new SqlExpression(null, Alias: alias, Subquery: source, SubqueryCorrelated: on is not null));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Expression<Func<T, object?>> property, WhereOperator @operator, Action<ISelectQueryBuilder<TInner>> configure,
        Expression<Func<T, TInner, bool>>? on = null, bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, _context.Cache), GetAlias<T>());
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, GetAlias, false, _context).Query);
        _builder.AddPredicate(new WhereSubqueryPredicate(column, keyword, source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Expression<Func<T, object?>> property, Action<ISelectQueryBuilder<TInner>> configure,
        Expression<Func<T, TInner, bool>>? on = null, bool negated = false, bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, _context.Cache), GetAlias<T>());
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, GetAlias, false, _context).Query);
        _builder.AddPredicate(new WhereSubqueryPredicate(column, negated ? "NOT IN" : "IN", source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> JoinSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        _builder.JoinKeyword(joinType);
        var source = SubqueryFactory.NamedColumns(SubqueryFactory.Create(configure, _context));
        Join<TJoined>(joinType, on, inclusivity);
        _builder.SetLastJoinSource(source);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties)
    {
        return Select<T>(properties);
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<TResult> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(
        Expression<Func<T, TResult>> projection)
    {
        Guard.NotNull(projection);
        if (_builder.HasColumns)
        {
            throw new InvalidOperationException("A typed projection must be the first selection.");
        }

        var expressions = ProjectionParser<T>.Parse(projection, _context.Cache, _context.Dialect);
        var snapshot = _builder.Snapshot(resolveProjectionAlias: GetAlias, projection: expressions);
        return new ProjectedSelectQueryBuilder<TResult>(snapshot, expressions.Select(expression => expression.Alias!).ToArray(), _context.Dialect);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property =>
            new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), ProjectionSource: typeof(TSource))).ToArray();
        _builder.AddColumns(columns);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrderBy<TValue>(
        Expression<Func<T, TValue>> property, SortDirection direction = SortDirection.Ascending)
    {
        return OrderBy<T, TValue>(property, direction);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrderBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, SortDirection direction = SortDirection.Ascending)
    {
        var alias = GetAlias<TSource>();
        _builder.AddOrderBy(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), direction);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        var alias = GetAlias<TSource>();
        _builder.AddCondition(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where<TSource, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return OrWhere<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        var alias = GetAlias<TSource>();
        _builder.AddCondition(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, _context.Cache), alias), @operator, value, upperBound, true);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return AndWhere(configure);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        return AddGroup(configure, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        return AddGroup(configure, true);
    }

    /// <summary>
    /// Configures and adds a typed WHERE condition group.
    /// </summary>
    private ISelectQueryBuilder<T> AddGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup<T>(_context, GetAlias);
        configure(group);
        _builder.AddGroup(group.Conditions, isOr);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Expression<Func<T, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        return Join<T, TJoined>(joinType, on, inclusivity);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType, Expression<Func<TSource, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        var keyword = _builder.JoinKeyword(joinType);

        if (inclusivity is not (JoinInclusivity.Inclusive or JoinInclusivity.Exclusive))
        {
            throw new ArgumentOutOfRangeException(nameof(inclusivity), inclusivity, "Unknown join inclusivity.");
        }

        if (inclusivity == JoinInclusivity.Exclusive && joinType is JoinType.Inner or JoinType.Cross)
        {
            throw new ArgumentException("Exclusive joins require Left, Right, or Full.", nameof(inclusivity));
        }

        var sourceAlias = GetAlias<TSource>();
        if (_aliases.ContainsKey(typeof(TJoined)))
        {
            throw new NotSupportedException("Each model type can appear only once in a query; self-joins are not supported.");
        }

        var joinedAlias = $"{_aliasPrefix}{_aliases.Count}";
        ColumnReference? left = null;
        ColumnReference? right = null;
        WherePredicate? exclusion = null;
        if (joinType == JoinType.Cross)
        {
            if (on is not null)
            {
                throw new ArgumentException("A cross join cannot have an ON expression.", nameof(on));
            }
        }
        else
        {
            Guard.NotNull(on);
            var (sourceColumn, joinedColumn) = ModelCorrelation.Parse(on, sourceAlias, joinedAlias, _context.Cache);
            left = sourceColumn;
            right = joinedColumn;
            if (inclusivity == JoinInclusivity.Exclusive)
            {
                exclusion = CreateExclusion(joinType, sourceColumn, joinedColumn);
            }
        }

        var table = ModelMetadata<TJoined>.GetTableName(_context.Cache);
        _builder.AddJoin(new JoinClause(keyword, table, joinedAlias, left, right, exclusion));
        _aliases.Add(typeof(TJoined), joinedAlias);
        return this;
    }

    /// <summary>
    /// Creates the null-check predicate for an exclusive outer join.
    /// </summary>
    private static WherePredicate CreateExclusion(JoinType joinType, ColumnReference left, ColumnReference right)
    {
        // Create a null check for an unmatched join column.
        static WhereCondition IsNull(ColumnReference column)
        {
            return WhereCondition.Create(column, WhereOperator.IsNull, null, null);
        }

        return joinType switch
        {
            JoinType.Left => IsNull(right),
            JoinType.Right => IsNull(left),
            JoinType.Full => new WherePredicateGroup([
                new WhereTerm(false, IsNull(left)),
                new WhereTerm(true, IsNull(right))
            ]),
            _ => throw new ArgumentOutOfRangeException(nameof(joinType), joinType, "Exclusive joins require Left, Right, or Full.")
        };
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return QueryRenderer.Build(_builder.Snapshot(resolveProjectionAlias: GetAlias), _context.Dialect);
    }

    /// <summary>
    /// Returns the query alias for a mapped model type.
    /// </summary>
    private string GetAlias<TSource>()
    {
        return GetAlias(typeof(TSource));
    }

    /// <summary>
    /// Returns the query alias for a mapped model type.
    /// </summary>
    private string GetAlias(Type model)
    {
        return _aliases.TryGetValue(model, out var alias)
            ? alias
            : throw new InvalidOperationException($"Model {model.Name} must be joined before it can be referenced.");
    }
}
