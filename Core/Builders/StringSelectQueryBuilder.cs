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

    internal StringSelectQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
        _conditions = new WhereGroup(context);
        _having = new WhereGroup(context);
    }

    public ISelectQueryBuilder Select(params string[] columns)
    {
        Guard.NotNull(columns);
        AddColumns(columns.Select(column => new ColumnReference(column)).ToArray());
        return this;
    }

    public ISelectQueryBuilder From(string table, string? alias = null)
    {
        SetTable(table, alias);
        _forceAlias = alias is not null;
        return this;
    }

    public ISelectQueryBuilder Distinct()
    {
        _distinct = true;
        return this;
    }

    public ISelectQueryBuilder GroupBy(params string[] columns)
    {
        Guard.NotNull(columns);
        AddGroupBy(columns.Select(column => new ColumnReference(column)).ToArray());
        return this;
    }

    public ISelectQueryBuilder Select(AggregateFunction function, string? column = null, string? alias = null)
    {
        AddAggregate(function, column is null ? null : new ColumnReference(column), alias);
        return this;
    }

    public ISelectQueryBuilder Having(AggregateFunction function, WhereOperator @operator, object? value,
        string? column = null, object? upperBound = null)
    {
        AddHaving(function, column is null ? null : new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    public ISelectQueryBuilder Having(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        AddHaving(new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    public ISelectQueryBuilder WhereColumns(string leftColumn, WhereOperator @operator, string rightColumn,
        string? leftAlias = null, string? rightAlias = null)
    {
        _conditions.WhereColumns(leftColumn, @operator, rightColumn, leftAlias, rightAlias);
        return this;
    }

    public ISelectQueryBuilder WhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, false);
    }

    public ISelectQueryBuilder OrWhereExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, false, true);
    }

    public ISelectQueryBuilder WhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, false);
    }

    public ISelectQueryBuilder OrWhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return AddExists(configure, true, true);
    }

    private ISelectQueryBuilder AddExists(Action<ISelectQueryBuilder> configure, bool negated, bool isOr)
    {
        AddPredicate(ExistsPredicateFactory.Create(configure, negated, _context), isOr);
        return this;
    }

    public ISelectQueryBuilder OrderBy(string column, SortDirection direction = SortDirection.Ascending)
    {
        AddOrderBy(new ColumnReference(column), direction);
        return this;
    }

    public ISelectQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    public ISelectQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return Where(column, @operator, value, upperBound);
    }

    public ISelectQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        _conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    public ISelectQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return AndWhere(configure);
    }

    public ISelectQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        _conditions.AndWhere(configure);
        return this;
    }

    public ISelectQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        _conditions.OrWhere(configure);
        return this;
    }

    public IBuiltQuery Build()
    {
        return QueryRenderer.Build(Snapshot(), _context.Dialect);
    }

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

    internal void AddColumns(ColumnReference[] columns)
    {
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        _columns.AddRange(columns.Select(column => new SqlExpression(column)));
    }

    internal void AddExpression(SqlExpression expression)
    {
        _columns.Add(expression);
    }

    internal bool HasColumns => _columns.Count != 0;

    internal void AddAggregate(AggregateFunction function, ColumnReference? column, string? alias)
    {
        _columns.Add(AggregateExpression.Create(function, column, alias));
    }

    internal void AddHaving(AggregateFunction function, ColumnReference? column, WhereOperator @operator, object? value, object? upperBound)
    {
        _having.AddPredicate(WhereCondition.Create(AggregateExpression.Create(function, column), @operator, value,
            upperBound));
    }

    internal void AddHaving(ColumnReference column, WhereOperator @operator, object? value, object? upperBound)
    {
        _having.AddPredicate(WhereCondition.Create(column, @operator, value, upperBound));
    }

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

    internal void AddCondition(ColumnReference column, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        _conditions.AddCondition(column, @operator, value, upperBound, isOr);
    }

    internal void AddGroup(WhereGroup group, bool isOr)
    {
        _conditions.AddGroup(group, isOr);
    }

    internal void AddPredicate(WherePredicate predicate, bool isOr = false)
    {
        _conditions.AddPredicate(predicate, isOr);
    }

    internal void SetCorrelation(WhereColumnsPredicate correlation)
    {
        _correlation = correlation;
        _forceAlias = true;
    }

    internal void AddJoin(JoinClause join)
    {
        _joins.Add(join);
    }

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
