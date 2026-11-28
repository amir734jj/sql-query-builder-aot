using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringSelectQueryBuilder : ISelectQueryBuilder
{
    private readonly QueryBuilderContext _context;
    private readonly List<SqlExpression> _columns = [];
    private readonly WhereGroup _conditions;
    private readonly List<JoinClause> _joins = [];
    private readonly List<(ColumnReference Column, string Direction)> _orderBy = [];
    private readonly List<ColumnReference> _groupBy = [];
    private readonly WhereGroup _having;
    private string? _table;
    private string? _alias;
    private bool _forceAlias;
    private bool _distinct;
    private WhereColumnsPredicate? _correlation;

    /// <summary>
    /// Initializes a name-based SELECT builder with the shared query context.
    /// </summary>
    internal StringSelectQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
        _conditions = new WhereGroup(context);
        _having = new WhereGroup(context);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Select(params string[] columns)
    {
        Guard.NotNull(columns);
        AddColumns(columns.Select(column => new ColumnReference(column)).ToArray());
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder From(string table, string? alias = null)
    {
        SetTable(table, alias);
        _forceAlias = alias is not null;
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Distinct()
    {
        _distinct = true;
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder GroupBy(params string[] columns)
    {
        Guard.NotNull(columns);
        AddGroupBy(columns.Select(column => new ColumnReference(column)).ToArray());
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Select(AggregateFunction function, string? column = null, string? alias = null)
    {
        AddAggregate(function, column is null ? null : new ColumnReference(column), alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Having(AggregateFunction function, WhereOperator @operator, object? value,
        string? column = null, object? upperBound = null)
    {
        AddHaving(function, column is null ? null : new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Having(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        AddHaving(new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null)
    {
        _conditions.WhereColumns(leftColumn, @operator, rightColumn, leftAlias, rightAlias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, true);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, true);
    }

    /// <summary>
    /// Adds an EXISTS or NOT EXISTS predicate to the WHERE clause.
    /// </summary>
    private ISelectQueryBuilder AddExists(Action<ISelectQueryBuilder> configure, bool negated, bool isOr)
    {
        AddPredicate(ExistsPredicateFactory.Create(configure, negated, _context), isOr);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrderBy(string column, SortDirection direction = SortDirection.Ascending)
    {
        AddOrderBy(new ColumnReference(column), direction);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        _conditions.AndWhere(configure);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        _conditions.OrWhere(configure);
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return QueryRenderer.Build(Snapshot(), _context.Dialect);
    }

    /// <summary>
    /// Creates and validates a query state snapshot, resolving typed projection aliases.
    /// </summary>
    internal QueryState Snapshot(bool forExists = false, Func<Type, string>? resolveProjectionAlias = null,
        IReadOnlyList<SqlExpression>? projection = null)
    {
        if (_table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        var conditions = _conditions.Terms.ToArray();
        if (_correlation is not null)
        {
            conditions = conditions.Length == 0
                ? [new WhereTerm(false, _correlation)]
                : [new WhereTerm(false, _correlation), new WhereTerm(false, new WherePredicateGroup(conditions))];
        }

        List<WhereTerm>? exclusions = null;
        foreach (var join in _joins)
        {
            if (join.Exclusion is { } exclusion)
            {
                exclusions ??= [];
                exclusions.Add(new WhereTerm(false, exclusion));
            }
        }

        if (exclusions is not null)
        {
            if (conditions.Length > 0)
            {
                exclusions.Add(new WhereTerm(false, new WherePredicateGroup(conditions)));
            }

            conditions = exclusions.ToArray();
        }

        var columns = (projection ?? _columns).Select(expression =>
        {
            // Resolve a typed projection column to its query alias.
            ColumnReference ResolveColumn(ColumnReference column)
            {
                if (column.ProjectionSource is not { } source)
                {
                    return column;
                }

                if (resolveProjectionAlias is null)
                {
                    throw new InvalidOperationException("A typed projection requires an alias resolver.");
                }

                return new ColumnReference(column.Name, resolveProjectionAlias(source));
            }

            // Resolve aliases throughout a projected arithmetic expression.
            ArithmeticExpression ResolveArithmetic(ArithmeticExpression node)
            {
                return node switch
                {
                    ArithmeticColumn item => new ArithmeticColumn(ResolveColumn(item.Column)),
                    ArithmeticBinary item => new ArithmeticBinary(item.Operator, ResolveArithmetic(item.Left), ResolveArithmetic(item.Right)),
                    ArithmeticValue => node,
                    _ => throw new InvalidOperationException("Unknown arithmetic expression.")
                };
            }

            return expression with
            {
                Column = expression.Column is null ? null : ResolveColumn(expression.Column),
                Arithmetic = expression.Arithmetic is null ? null : ResolveArithmetic(expression.Arithmetic)
            };
        }).ToArray();
        var query = new QueryState(
            _table, _alias, _forceAlias || _joins.Count > 0 || QueryStateValidator.HasCorrelation(_conditions.Terms),
            _distinct, columns, _joins.ToArray(), conditions,
            _groupBy.ToArray(), _having.Terms.ToArray(), _orderBy.ToArray());
        QueryStateValidator.Validate(query, forExists);
        return query;
    }

    /// <summary>
    /// Sets the source table and optional alias.
    /// </summary>
    internal void SetTable(string table, string? alias)
    {
        Guard.NotNullOrWhiteSpace(table);
        if (alias is not null)
        {
            Guard.NotNullOrWhiteSpace(alias);
        }

        _table = table;
        _alias = alias;
    }

    /// <summary>
    /// Adds columns to the selection.
    /// </summary>
    internal void AddColumns(ColumnReference[] columns)
    {
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        _columns.AddRange(columns.Select(column => new SqlExpression(column)));
    }

    /// <summary>
    /// Adds an expression to the selection.
    /// </summary>
    internal void AddExpression(SqlExpression expression)
    {
        _columns.Add(expression);
    }

    internal bool HasColumns => _columns.Count != 0;

    /// <summary>
    /// Adds an aggregate expression to the selection.
    /// </summary>
    internal void AddAggregate(AggregateFunction function, ColumnReference? column, string? alias)
    {
        _columns.Add(AggregateExpression.Create(function, column, alias));
    }

    /// <summary>
    /// Adds a condition to the HAVING clause.
    /// </summary>
    internal void AddHaving(AggregateFunction function, ColumnReference? column, WhereOperator @operator, object? value, object? upperBound)
    {
        _having.AddPredicate(WhereCondition.Create(AggregateExpression.Create(function, column), @operator, value,
            upperBound));
    }

    /// <summary>
    /// Adds a condition to the HAVING clause.
    /// </summary>
    internal void AddHaving(ColumnReference column, WhereOperator @operator, object? value, object? upperBound)
    {
        _having.AddPredicate(WhereCondition.Create(column, @operator, value, upperBound));
    }

    /// <summary>
    /// Adds columns to the GROUP BY clause.
    /// </summary>
    internal void AddGroupBy(ColumnReference[] columns)
    {
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one grouping column is required.", nameof(columns));
        }

        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column.Name);
        }

        _groupBy.AddRange(columns);
    }

    /// <summary>
    /// Adds a column condition to the WHERE clause.
    /// </summary>
    internal void AddCondition(ColumnReference column, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        _conditions.AddCondition(column, @operator, value, upperBound, isOr);
    }

    /// <summary>
    /// Adds a parenthesized group to the WHERE clause.
    /// </summary>
    internal void AddGroup(WhereGroup group, bool isOr)
    {
        _conditions.AddGroup(group, isOr);
    }

    /// <summary>
    /// Adds a predicate to the WHERE clause.
    /// </summary>
    internal void AddPredicate(WherePredicate predicate, bool isOr = false)
    {
        _conditions.AddPredicate(predicate, isOr);
    }

    /// <summary>
    /// Sets the outer-column correlation for an EXISTS subquery.
    /// </summary>
    internal void SetCorrelation(WhereColumnsPredicate correlation)
    {
        _correlation = correlation;
        _forceAlias = true;
    }

    /// <summary>
    /// Adds a join to the query.
    /// </summary>
    internal void AddJoin(JoinClause join)
    {
        _joins.Add(join);
    }

    /// <summary>
    /// Adds a column and direction to the ORDER BY clause.
    /// </summary>
    internal void AddOrderBy(ColumnReference column, SortDirection direction)
    {
        Guard.NotNullOrWhiteSpace(column.Name);
        var keyword = direction switch
        {
            SortDirection.Ascending => "ASC",
            SortDirection.Descending => "DESC",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown sort direction.")
        };
        _orderBy.Add((column, keyword));
    }

}
