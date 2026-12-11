// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Typed.Predicates;
using SqlQueryBuilderAot.Builders.Untyped.Queries;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Joins;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Expressions;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <content>Provides a type-mapped SQL SELECT builder.</content>
internal partial class TypedSelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : ISelectQueryBuilder<T>
{
    private readonly QueryBuilderContext context;

    private readonly StringSelectQueryBuilder builder;

    private readonly Dictionary<Type, string> aliases;

    private readonly Dictionary<string, Type> aliasTypes;

    private readonly string aliasPrefix;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedSelectQueryBuilder{T}"/> class.
    /// Initializes a typed SELECT builder and its root model alias.
    /// </summary>
    /// <param name="context">The context value.</param>
    /// <param name="alias">The alias value.</param>
    internal TypedSelectQueryBuilder(QueryBuilderContext context, string alias = "t0")
    {
        this.context = context;
        this.builder = new StringSelectQueryBuilder(context);
        this.aliases = new Dictionary<Type, string> { [typeof(T)] = alias };
        this.aliasTypes = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase) { [alias] = typeof(T) };
        this.aliasPrefix = alias[..^1];
        this.builder.SetTable(ModelMetadata<T>.GetTableName(context.Cache), alias);
    }

    /// <summary>Initializes a new instance of the <see cref="TypedSelectQueryBuilder{T}"/> class sharing an existing query.</summary>
    /// <param name="source">The existing builder.</param>
    internal TypedSelectQueryBuilder(TypedSelectQueryBuilder<T> source)
    {
        this.context = source.context;
        this.builder = source.builder;
        this.aliases = source.aliases;
        this.aliasTypes = source.aliasTypes;
        this.aliasPrefix = source.aliasPrefix;
    }

    /// <summary>Gets the shared rendering and metadata context.</summary>
    internal QueryBuilderContext Context => this.context;

    /// <inheritdoc />
    public ISelectQueryBuilder<T> FromSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure)
    {
        this.builder.ValidateSourceNotSpecified();
        var source = SubqueryFactory.NamedColumns(SubqueryFactory.Create(configure, this.context));
        this.builder.SetSource(source, this.GetAlias<T>());
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> With(string name, Action<ISelectQueryBuilder> configure)
    {
        this.builder.With(name, configure);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WithRecursive(string name, Action<ISelectQueryBuilder> configure)
    {
        this.builder.WithRecursive(name, configure);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> FromCte(string name)
    {
        this.builder.FromCte(name, this.GetAlias<T>());
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, string alias, Expression<Func<T, TInner, bool>>? on = null)
    {
        Guard.NotNullOrWhiteSpace(alias);
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, this.GetAlias, false, this.context).Query);
        this.builder.AddExpression(new SqlExpression(null, Alias: alias, Subquery: source, SubqueryCorrelated: on is not null));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            WhereOperator @operator,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, this.context.Cache), this.GetAlias<T>());
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, this.GetAlias, false, this.context).Query);
        this.builder.AddPredicate(new WhereSubqueryPredicate(column, keyword, source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool negated = false,
            bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, this.context.Cache), this.GetAlias<T>());
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, this.GetAlias, false, this.context).Query);
        this.builder.AddPredicate(new WhereSubqueryPredicate(column, negated ? "NOT IN" : "IN", source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> JoinSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        this.builder.JoinKeyword(joinType);
        var source = SubqueryFactory.NamedColumns(SubqueryFactory.Create(configure, this.context));
        this.Join<TJoined>(joinType, on, inclusivity);
        this.builder.SetLastJoinSource(source);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties)
    {
        return this.Select<T>(properties);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select(string wildcard)
    {
        if (wildcard != "*")
        {
            throw new ArgumentException("Only '*' is supported for a typed wildcard selection.", nameof(wildcard));
        }

        this.builder.Select(wildcard);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectAll() => this.Select("*");

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectRaw(string sql, string? alias = null, params object?[] parameters)
    {
        this.builder.SelectRaw(sql, alias, parameters);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectJsonText(Expression<Func<T, object?>> property, string path, string alias)
    {
        return this.SelectJsonText<T>(property, path, alias);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereJsonText(
        Expression<Func<T, object?>> property, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        return this.WhereJsonText<T>(property, path, @operator, value, upperBound, or);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereJsonText<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        Expression<Func<TSource, object?>> property, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), this.GetAlias<TSource>());
        this.builder.AddPredicate(JsonExpressions.Condition(column, path, @operator, value, upperBound, this.context.Dialect), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectJsonText<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        Expression<Func<TSource, object?>> property, string path, string alias)
    {
        var column = new ColumnReference(
            ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), ProjectionSource: typeof(TSource));
        this.builder.AddJsonText(column, path, alias);
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<TResult> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(
        Expression<Func<T, TResult>> projection)
    {
        Guard.NotNull(projection);
        if (this.builder.HasColumns)
        {
            throw new InvalidOperationException("A typed projection must be the first selection.");
        }

        var expressions = ProjectionParser<T>.Parse(projection, this.context.Cache, this.context.Dialect);
        var snapshot = this.builder.Snapshot(resolveProjectionAlias: this.GetAlias, projection: expressions);
        return new ProjectedSelectQueryBuilder<TResult>(snapshot, expressions.Select(expression => expression.Alias!).ToArray(), this.context);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Select<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        params Expression<Func<TSource, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property =>
            new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), ProjectionSource: typeof(TSource))).ToArray();
        this.builder.AddColumns(columns);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> SelectAs<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        string alias,
        params Expression<Func<TSource, object?>>[] properties)
    {
        Guard.NotNullOrWhiteSpace(alias);
        Guard.NotNull(properties);
        if (!this.aliasTypes.TryGetValue(alias, out var model) || model != typeof(TSource))
        {
            throw new ArgumentException("The alias must refer to a joined source of the selected model type.", nameof(alias));
        }

        var columns = properties.Select(property =>
            new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), alias)).ToArray();
        this.builder.AddColumns(columns);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> property)
    {
        return this.OrderBy<T, TValue>(property);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrderByDescending<TValue>(Expression<Func<T, TValue>> property)
    {
        return this.OrderByDescending<T, TValue>(property);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrderBy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property)
    {
        var alias = this.GetAlias<TSource>();
        this.builder.AddOrderBy(this.ParseExpression(property, alias), SortDirection.Ascending);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrderByDescending<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property)
    {
        var alias = this.GetAlias<TSource>();
        this.builder.AddOrderBy(this.ParseExpression(property, alias), SortDirection.Descending);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, true);

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereRaw(string sql, params object?[] parameters)
    {
        this.builder.WhereRaw(sql, parameters);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhereRaw(string sql, params object?[] parameters)
        => this.WhereRaw(sql, parameters);

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhereRaw(string sql, params object?[] parameters)
    {
        this.builder.OrWhereRaw(sql, parameters);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        var alias = this.GetAlias<TSource>();
        var expression = this.ParseExpression(property, alias);
        this.builder.AddPredicate(WhereCondition.Create(expression, @operator, value, upperBound));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where<TSource, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.OrWhere<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        var alias = this.GetAlias<TSource>();
        var expression = this.ParseExpression(property, alias);
        var condition = WhereCondition.Create(expression, @operator, value, upperBound);
        this.builder.AddPredicate(condition, true);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Where(Action<IWhereGroup<T>> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        return this.AddGroup(configure, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        return this.AddGroup(configure, true);
    }

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, T, TJoined> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            Expression<Func<T, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        return this.Join<T, TJoined>(joinType, on, inclusivity);
    }

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TSource, TJoined> Join<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
            JoinType joinType,
            Expression<Func<TSource, TJoined, bool>>? on = null,
            JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        var keyword = this.builder.JoinKeyword(joinType);

        if (inclusivity is not (JoinInclusivity.Inclusive or JoinInclusivity.Exclusive))
        {
            throw new ArgumentOutOfRangeException(nameof(inclusivity), inclusivity, "Unknown join inclusivity.");
        }

        if (inclusivity == JoinInclusivity.Exclusive && joinType is JoinType.Inner or JoinType.Cross)
        {
            throw new ArgumentException("Exclusive joins require Left, Right, or Full.", nameof(inclusivity));
        }

        var sourceAlias = this.GetAlias<TSource>();
        if (this.aliases.ContainsKey(typeof(TJoined)))
        {
            throw new NotSupportedException("Each model type can appear only once with Join; use JoinAs with explicit aliases for repeated model types.");
        }

        var joinedAlias = this.NextAlias();
        WherePredicate? predicate = null;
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
            if (on.Body is BinaryExpression { NodeType: ExpressionType.AndAlso })
            {
                predicate = ModelCorrelation.ParsePredicate(
                    on, sourceAlias, joinedAlias, this.context.Cache);
            }
            else
            {
                var (sourceColumn, joinedColumn) = ModelCorrelation.Parse(
                    on, sourceAlias, joinedAlias, this.context.Cache);
                left = sourceColumn;
                right = joinedColumn;
            }

            if (inclusivity == JoinInclusivity.Exclusive)
            {
                if (left is null || right is null)
                {
                    throw new ArgumentException(
                        "Exclusive joins require an equality between two mapped columns.",
                        nameof(on));
                }

                exclusion = CreateExclusion(joinType, left, right);
            }
        }

        var table = ModelMetadata<TJoined>.GetTableName(this.context.Cache);
        this.builder.AddJoin(new JoinClause(
            keyword, table, joinedAlias, left, right, exclusion, On: predicate));
        this.aliases.Add(typeof(TJoined), joinedAlias);
        this.aliasTypes.Add(joinedAlias, typeof(TJoined));
        return new JoinedSelectQueryBuilder<T, TSource, TJoined>(this, sourceAlias, joinedAlias);
    }

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TSource, TJoined> JoinAs<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TJoined>(
        JoinType joinType,
        string sourceAlias,
        string joinedAlias,
        Expression<Func<TSource, TJoined, bool>>? on = null,
        JoinInclusivity inclusivity = JoinInclusivity.Inclusive)
    {
        var keyword = this.builder.JoinKeyword(joinType);
        Guard.NotNullOrWhiteSpace(sourceAlias);
        Guard.NotNullOrWhiteSpace(joinedAlias);
        if (!this.aliasTypes.TryGetValue(sourceAlias, out var sourceType) || sourceType != typeof(TSource))
        {
            throw new ArgumentException("The source alias must refer to a joined source of the specified model type.", nameof(sourceAlias));
        }

        if (this.aliasTypes.ContainsKey(joinedAlias))
        {
            throw new ArgumentException("Join aliases must be unique.", nameof(joinedAlias));
        }

        if (inclusivity is not (JoinInclusivity.Inclusive or JoinInclusivity.Exclusive))
        {
            throw new ArgumentOutOfRangeException(nameof(inclusivity), inclusivity, "Unknown join inclusivity.");
        }

        if (inclusivity == JoinInclusivity.Exclusive && joinType is JoinType.Inner or JoinType.Cross)
        {
            throw new ArgumentException("Exclusive joins require Left, Right, or Full.", nameof(inclusivity));
        }

        WherePredicate? predicate = null;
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
            predicate = JoinPredicateParser.Parse(on, this.context.Cache, sourceAlias, joinedAlias, this.context.Dialect);
            if (predicate is WhereColumnsPredicate columns)
            {
                left = columns.Left;
                right = columns.Right;
            }

            if (inclusivity == JoinInclusivity.Exclusive)
            {
                if (left is null || right is null)
                {
                    throw new ArgumentException("Exclusive joins require an equality between two mapped columns.", nameof(on));
                }

                exclusion = CreateExclusion(joinType, left, right);
            }
        }

        this.builder.AddJoin(new JoinClause(
            keyword,
            ModelMetadata<TJoined>.GetTableName(this.context.Cache),
            joinedAlias,
            left,
            right,
            exclusion,
            On: predicate));
        this.aliasTypes.Add(joinedAlias, typeof(TJoined));
        if (!this.aliases.ContainsKey(typeof(TJoined)))
        {
            this.aliases.Add(typeof(TJoined), joinedAlias);
        }

        return new JoinedSelectQueryBuilder<T, TSource, TJoined>(this, sourceAlias, joinedAlias);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Limit(int count)
    {
        this.builder.Limit(count);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Offset(int count)
    {
        this.builder.Offset(count);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> Union(Action<ISelectQueryBuilder<T>> configure)
    {
        return this.AddUnion(configure, all: false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> UnionAll(Action<ISelectQueryBuilder<T>> configure)
    {
        return this.AddUnion(configure, all: true);
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return this.context.BuildSelect(this.builder.Snapshot(resolveProjectionAlias: this.GetAlias));
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.context.BuildSelectPlan(this.builder.Snapshot(resolveProjectionAlias: this.GetAlias));
    }

    /// <summary>Adds a configured typed SELECT as a UNION branch.</summary>
    /// <param name="configure">Configures the branch query.</param>
    /// <param name="all">Whether to preserve duplicate rows.</param>
    /// <returns>The current query builder.</returns>
    internal ISelectQueryBuilder<T> AddUnion(Action<ISelectQueryBuilder<T>> configure, bool all)
    {
        Guard.NotNull(configure);
        var branch = new TypedSelectQueryBuilder<T>(this.context);
        configure(branch);
        this.builder.AddUnion(branch.builder.Snapshot(resolveProjectionAlias: branch.GetAlias), all);
        return this;
    }

    /// <summary>Adds an ordering for a parsed named-join column.</summary>
    /// <param name="column">The mapped column.</param>
    /// <param name="direction">The direction.</param>
    internal void AddOrderBy(ColumnReference column, SortDirection direction)
    {
        this.builder.AddOrderBy(column, direction);
    }

    /// <summary>Adds a parsed joined filter.</summary>
    /// <param name="predicate">The SQL predicate.</param>
    /// <param name="or">Whether to combine using OR.</param>
    internal void AddJoinedPredicate(WherePredicate predicate, bool or)
    {
        this.builder.AddPredicate(predicate, or);
    }

    /// <summary>Resolves the alias of a model already participating in the query.</summary>
    /// <param name="model">The model type.</param>
    /// <returns>The SQL alias.</returns>
    internal string GetAlias(Type model)
    {
        return this.aliases.TryGetValue(model, out var alias)
            ? alias
            : throw new InvalidOperationException($"Model {model.Name} must be joined before it can be referenced.");
    }

    /// <summary>
    /// Creates the null-check predicate for an exclusive outer join.
    /// </summary>
    /// <param name="joinType">The join type value.</param>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>The operation result.</returns>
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
                new WhereTerm(true, IsNull(right)),
            ]),
            _ => throw new ArgumentOutOfRangeException(nameof(joinType), joinType, "Exclusive joins require Left, Right, or Full."),
        };
    }

    private string NextAlias()
    {
        var index = this.aliasTypes.Count;
        string alias;
        do
        {
            alias = $"{this.aliasPrefix}{index++}";
        }
        while (this.aliasTypes.ContainsKey(alias));

        return alias;
    }

    private ISelectQueryBuilder<T> AddPredicate(Expression<Func<T, bool>> predicate, bool or)
    {
        this.builder.AddPredicate(
            TypedPredicateParser<T>.Parse(predicate, this.context.Cache, this.GetAlias<T>(), this.context.Dialect), or);
        return this;
    }

    /// <summary>
    /// Configures and adds a typed WHERE condition group.
    /// </summary>
    /// <param name="configure">The configure value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <returns>The operation result.</returns>
    private ISelectQueryBuilder<T> AddGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new TypedWhereGroup<T>(this.context, this.GetAlias);
        configure(group);
        this.builder.AddGroup(group.Conditions, isOr);
        return this;
    }

    /// <summary>
    /// Returns the query alias for a mapped model type.
    /// </summary>
    /// <typeparam name="TSource">The tsource type.</typeparam>
    /// <returns>The operation result.</returns>
    private string GetAlias<TSource>()
    {
        return this.GetAlias(typeof(TSource));
    }

    private SqlExpression ParseExpression<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> expression, string alias)
    {
        Guard.NotNull(expression);
        var arithmetic = ArithmeticProjection<TSource>.Parse(
            expression.Body, expression.Parameters[0], this.context.Cache, this.context.Dialect);
        var resolved = this.ResolveAlias(arithmetic, alias);
        return resolved is ArithmeticColumn column
            ? new SqlExpression(column.Column)
            : new SqlExpression(null, Arithmetic: resolved);
    }

    private ArithmeticExpression ResolveAlias(ArithmeticExpression expression, string alias) => expression switch
    {
        ArithmeticColumn column => new ArithmeticColumn(new ColumnReference(column.Column.Name, alias)),
        ArithmeticBinary binary => new ArithmeticBinary(binary.Operator, this.ResolveAlias(binary.Left, alias), this.ResolveAlias(binary.Right, alias)),
        ArithmeticUnary unary => new ArithmeticUnary(unary.Operator, this.ResolveAlias(unary.Operand, alias)),
        ArithmeticCast cast => new ArithmeticCast(this.ResolveAlias(cast.Operand, alias), cast.Type),
        ArithmeticFunction function => new ArithmeticFunction(function.Name, function.Arguments.Select(argument => this.ResolveAlias(argument, alias)).ToArray()),
        ArithmeticCoalesce coalesce => new ArithmeticCoalesce(this.ResolveAlias(coalesce.Left, alias), this.ResolveAlias(coalesce.Right, alias)),
        ArithmeticConditional conditional => new ArithmeticConditional(
            this.ResolveAlias(conditional.Test, alias), this.ResolveAlias(conditional.IfTrue, alias), this.ResolveAlias(conditional.IfFalse, alias)),
        ArithmeticValue => expression,
        _ => throw new InvalidOperationException("Unknown arithmetic expression."),
    };
}
