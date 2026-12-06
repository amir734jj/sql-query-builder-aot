// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Queries;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Builders.Untyped.Queries;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the ProjectedSelectQueryBuilder value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class ProjectedSelectQueryBuilder<T> : IProjectedSelectQueryBuilder<T>
{
    private readonly QueryState source;

    private readonly QueryBuilderContext context;

    private readonly HashSet<string> aliases;

    private readonly List<SqlExpression> columns = [];

    private readonly List<WhereTerm> conditions = [];

    private readonly List<(SqlExpression Expression, string Direction)> orderBy = [];

    private readonly List<UnionQuery> unions = [];

    private int? limit;

    private int? offset;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectedSelectQueryBuilder{T}"/> class.
    /// Initializes an outer SELECT over the supplied typed projection.
    /// </summary>
    /// <param name="source">The source value.</param>
    /// <param name="aliases">The aliases value.</param>
    /// <param name="context">The context value.</param>
    internal ProjectedSelectQueryBuilder(QueryState source, string[] aliases, QueryBuilderContext context)
    {
        this.source = source;
        this.context = context;
        this.aliases = new HashSet<string>(aliases, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        if (properties.Length == 0)
        {
            throw new ArgumentException("At least one projected property is required.", nameof(properties));
        }

        var columns = properties.Select(this.GetColumn).Select(column => new SqlExpression(column)).ToArray();
        this.columns.AddRange(columns);
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> SelectRaw(string sql, string? alias = null, params object?[] parameters)
    {
        if (alias is not null)
        {
            Guard.NotNullOrWhiteSpace(alias);
        }

        this.columns.Add(new SqlExpression(null, Alias: alias, RawSql: RawSqlFragment.Create(sql, parameters)));
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Where(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> AndWhere(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrWhere(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, true);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> WhereRaw(string sql, params object?[] parameters)
        => this.AddRawPredicate(sql, parameters, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> AndWhereRaw(string sql, params object?[] parameters)
        => this.AddRawPredicate(sql, parameters, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrWhereRaw(string sql, params object?[] parameters)
        => this.AddRawPredicate(sql, parameters, true);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Where<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null) =>
        this.AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null) =>
        this.AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null) =>
        this.AddCondition(property, @operator, value, upperBound, true);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrderBy<TValue>(
        Expression<Func<T, TValue>> property)
    {
        return this.AddOrderBy(property, SortDirection.Ascending);
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrderByDescending<TValue>(Expression<Func<T, TValue>> property)
    {
        return this.AddOrderBy(property, SortDirection.Descending);
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Limit(int count)
    {
        Guard.NotNegative(count);
        if (this.limit.HasValue)
        {
            throw new InvalidOperationException("LIMIT can only be specified once per query.");
        }

        this.limit = count;
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Offset(int count)
    {
        Guard.NotNegative(count);
        if (this.offset.HasValue)
        {
            throw new InvalidOperationException("OFFSET can only be specified once per query.");
        }

        this.offset = count;
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Union(Action<ISelectQueryBuilder> configure)
    {
        return this.AddUnion(configure, all: false);
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> UnionAll(Action<ISelectQueryBuilder> configure)
    {
        return this.AddUnion(configure, all: true);
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        var query = this.Snapshot();
        return this.context.BuildSelect(query);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.context.BuildSelectPlan(this.Snapshot());
    }

    private QueryState Snapshot()
    {
        var columns = this.columns.Count == 0
            ? this.source.Columns.Select(expression => new SqlExpression(new ColumnReference(expression.Alias!))).ToArray()
            : this.columns.ToArray();
        var query = new QueryState(
            new TableName("projection"),
            "projection",
            true,
            false,
            columns,
            [],
            this.conditions.ToArray(),
            [],
            [],
            this.orderBy.ToArray(),
            this.source,
            this.limit,
            this.offset,
            this.unions.ToArray());
        QueryStateValidator.Validate(query, forExists: false, this.context.Dialect);
        return query;
    }

    private IProjectedSelectQueryBuilder<T> AddUnion(Action<ISelectQueryBuilder> configure, bool all)
    {
        Guard.NotNull(configure);
        var branch = new StringSelectQueryBuilder(this.context);
        configure(branch);
        this.unions.Add(new UnionQuery(branch.Snapshot(), all));
        return this;
    }

    private IProjectedSelectQueryBuilder<T> AddOrderBy<TValue>(Expression<Func<T, TValue>> property, SortDirection direction)
    {
        var keyword = direction == SortDirection.Ascending ? "ASC" : "DESC";
        this.orderBy.Add((new SqlExpression(this.GetColumn(property)), keyword));
        return this;
    }

    private IProjectedSelectQueryBuilder<T> AddPredicate(Expression<Func<T, bool>> predicate, bool or)
    {
        Guard.NotNull(predicate);
        var parameter = predicate.Parameters[0];
        var parsed = PredicateParser.Parse(
            predicate.Body,
            expression =>
            {
                expression = PredicateParser.Unwrap(expression);

                if (expression is not MemberExpression member || member.Expression != parameter)
                {
                    return null;
                }

                return this.GetColumn(Expression.Lambda<Func<T, object?>>(Expression.Convert(expression, typeof(object)), parameter));
            },
            this.context.Dialect);
        this.conditions.Add(new WhereTerm(or, parsed));
        return this;
    }

    private IProjectedSelectQueryBuilder<T> AddRawPredicate(string sql, object?[] parameters, bool or)
    {
        this.conditions.Add(new WhereTerm(or, new WhereRawPredicate(RawSqlFragment.Create(sql, parameters))));
        return this;
    }

    /// <summary>
    /// Adds a condition on a projected property to the outer query.
    /// </summary>
    /// <param name="property">The property value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    /// <returns>The operation result.</returns>
    private IProjectedSelectQueryBuilder<T> AddCondition<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value,
        object? upperBound,
        bool isOr)
    {
        this.conditions.Add(new WhereTerm(isOr, WhereCondition.Create(this.GetColumn(property), @operator, value, upperBound)));
        return this;
    }

    /// <summary>
    /// Resolves and validates a property present in the projection.
    /// </summary>
    /// <param name="property">The property value.</param>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    /// <returns>The operation result.</returns>
    private ColumnReference GetColumn<TValue>(Expression<Func<T, TValue>> property)
    {
        Guard.NotNull(property);
        var body = property.Body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type: var type } unary
            && type == typeof(object))
        {
            body = unary.Operand;
        }

        if (body is not MemberExpression { Member: PropertyInfo member } selected
            || selected.Expression != property.Parameters[0] || !this.aliases.Contains(member.Name))
        {
            throw new ArgumentException("Select a property present in the projection.", nameof(property));
        }

        return new ColumnReference(member.Name);
    }
}
