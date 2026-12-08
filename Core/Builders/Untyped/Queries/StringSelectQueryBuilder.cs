// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Queries;

using SqlQueryBuilderAot.Builders.Untyped.Predicates;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Joins;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Expressions;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Builds a SELECT query using table and column names.</summary>
internal sealed class StringSelectQueryBuilder : ISelectQueryBuilder
{
    private readonly QueryBuilderContext context;

    private readonly List<SqlExpression> columns = [];

    private readonly WhereGroup conditions;

    private readonly List<JoinClause> joins = [];

    private readonly List<(SqlExpression Expression, string Direction)> orderBy = [];

    private readonly List<UnionQuery> unions = [];

    private readonly List<CteClause> ctes = [];

    private readonly List<ColumnReference> groupBy = [];

    private readonly WhereGroup having;

    private TableName? table;

    private string? alias;

    private bool forceAlias;

    private bool distinct;

    private WhereColumnsPredicate? correlation;

    private QueryState? source;

    private bool sourceSpecified;

    private int? limit;

    private int? offset;

    /// <summary>
    /// Initializes a new instance of the <see cref="StringSelectQueryBuilder"/> class.
    /// Initializes a name-based SELECT builder with the shared query context.
    /// </summary>
    /// <param name="context">The shared dialect and query caches.</param>
    internal StringSelectQueryBuilder(QueryBuilderContext context)
    {
        this.context = context;
        this.conditions = new WhereGroup(context);
        this.having = new WhereGroup(context);
    }

    /// <summary>Gets a value indicating whether the query has selected columns.</summary>
    internal bool HasColumns => this.columns.Count != 0;

    /// <inheritdoc />
    public ISelectQueryBuilder Select(params string[] columns)
    {
        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
        }

        foreach (var column in columns)
        {
            this.AddExpression(new SqlExpression(new ColumnReference(column), IsWildcard: column == "*"));
        }

        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder SelectAll() => this.Select("*");

    /// <inheritdoc />
    public ISelectQueryBuilder SelectRaw(string sql, string? alias = null, params object?[] parameters)
    {
        if (alias is not null)
        {
            Guard.NotNullOrWhiteSpace(alias);
        }

        this.AddExpression(new SqlExpression(null, Alias: alias, RawSql: RawSqlFragment.Create(sql, parameters)));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereRaw(string sql, params object?[] parameters)
    {
        this.AddPredicate(new WhereRawPredicate(RawSqlFragment.Create(sql, parameters)));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder AndWhereRaw(string sql, params object?[] parameters)
        => this.WhereRaw(sql, parameters);

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhereRaw(string sql, params object?[] parameters)
    {
        this.AddPredicate(new WhereRawPredicate(RawSqlFragment.Create(sql, parameters)), true);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder SelectColumn(string column, string sourceAlias)
    {
        Guard.NotNullOrWhiteSpace(column);
        Guard.NotNullOrWhiteSpace(sourceAlias);
        this.AddExpression(new SqlExpression(new ColumnReference(column, sourceAlias), IsWildcard: column == "*"));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder SelectColumn(string column, string sourceAlias, string outputAlias)
    {
        Guard.NotNullOrWhiteSpace(column);
        Guard.NotNullOrWhiteSpace(sourceAlias);
        Guard.NotNullOrWhiteSpace(outputAlias);
        this.AddExpression(new SqlExpression(new ColumnReference(column, sourceAlias), Alias: outputAlias));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder SelectJsonText(string column, string path, string alias, string? sourceAlias = null)
    {
        if (sourceAlias is not null)
        {
            Guard.NotNullOrWhiteSpace(sourceAlias);
        }

        this.AddJsonText(new ColumnReference(column, sourceAlias), path, alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereJsonText(
        string column, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false, string? sourceAlias = null)
    {
        if (sourceAlias is not null)
        {
            Guard.NotNullOrWhiteSpace(sourceAlias);
        }

        this.conditions.AddJsonCondition(new ColumnReference(column, sourceAlias), path, @operator, value, upperBound, or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder From(string table, string? alias = null)
    {
        this.SetTable(new TableName(table), alias);
        this.sourceSpecified = true;
        this.forceAlias = alias is not null;
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder With(string name, Action<ISelectQueryBuilder> configure)
        => this.AddCte(name, configure, recursive: false);

    /// <inheritdoc />
    public ISelectQueryBuilder WithRecursive(string name, Action<ISelectQueryBuilder> configure)
        => this.AddCte(name, configure, recursive: true);

    /// <inheritdoc />
    public ISelectQueryBuilder FromSubquery(Action<ISelectQueryBuilder> configure, string alias)
    {
        Guard.NotNullOrWhiteSpace(alias);
        this.ValidateSourceNotSpecified();
        this.SetSource(SubqueryFactory.NamedColumns(SubqueryFactory.Create(configure, this.context)), alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder SelectSubquery(Action<ISelectQueryBuilder> configure, string alias)
    {
        Guard.NotNullOrWhiteSpace(alias);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, this.context));
        this.AddExpression(new SqlExpression(null, Alias: alias, Subquery: source));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereSubquery(string column, WhereOperator @operator, Action<ISelectQueryBuilder> configure, bool or = false)
    {
        Guard.NotNullOrWhiteSpace(column);
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, this.context));
        this.AddPredicate(new WhereSubqueryPredicate(new ColumnReference(column), keyword, source), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereInSubquery(string column, Action<ISelectQueryBuilder> configure, bool negated = false, bool or = false)
    {
        Guard.NotNullOrWhiteSpace(column);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, this.context));
        this.AddPredicate(new WhereSubqueryPredicate(new ColumnReference(column), negated ? "NOT IN" : "IN", source), or);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder JoinSubquery(
        JoinType joinType,
        Action<ISelectQueryBuilder> configure,
        string alias,
        string? leftColumn = null,
        string? rightColumn = null,
        string? leftAlias = null)
    {
        Guard.NotNullOrWhiteSpace(alias);
        var keyword = this.JoinKeyword(joinType);
        if (this.table is null)
        {
            throw new InvalidOperationException("A source table must be specified before joining.");
        }

        var rootAlias = this.alias ?? this.table.Name;
        if (string.Equals(alias, rootAlias, StringComparison.OrdinalIgnoreCase)
            || this.joins.Any(join => string.Equals(join.Alias, alias, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Join aliases must be unique.", nameof(alias));
        }

        ColumnReference? left = null;
        ColumnReference? right = null;
        if (joinType == JoinType.Cross)
        {
            if (leftColumn is not null || rightColumn is not null || leftAlias is not null)
            {
                throw new ArgumentException("A cross join cannot have an ON condition.");
            }
        }
        else
        {
            Guard.NotNullOrWhiteSpace(leftColumn);
            Guard.NotNullOrWhiteSpace(rightColumn);
            if (leftAlias is not null && leftAlias != rootAlias && !this.joins.Any(join => join.Alias == leftAlias))
            {
                throw new ArgumentException("The left alias must refer to the source or a previous join.", nameof(leftAlias));
            }

            left = new ColumnReference(leftColumn, leftAlias ?? rootAlias);
            right = new ColumnReference(rightColumn, alias);
        }

        var source = SubqueryFactory.NamedColumns(SubqueryFactory.Create(configure, this.context));
        this.alias = rootAlias;
        this.forceAlias = true;
        this.AddJoin(new JoinClause(keyword, new TableName(alias), alias, left, right, Source: source));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Join(
        JoinType joinType,
        string table,
        string alias,
        string? leftColumn = null,
        string? rightColumn = null,
        string? leftAlias = null)
    {
        Guard.NotNullOrWhiteSpace(alias);
        var keyword = this.JoinKeyword(joinType);
        if (this.table is null)
        {
            throw new InvalidOperationException("A source table must be specified before joining.");
        }

        var rootAlias = this.alias ?? this.table.Name;
        if (string.Equals(alias, rootAlias, StringComparison.OrdinalIgnoreCase)
            || this.joins.Any(join => string.Equals(join.Alias, alias, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Join aliases must be unique.", nameof(alias));
        }

        ColumnReference? left = null;
        ColumnReference? right = null;
        if (joinType == JoinType.Cross)
        {
            if (leftColumn is not null || rightColumn is not null || leftAlias is not null)
            {
                throw new ArgumentException("A cross join cannot have an ON condition.");
            }
        }
        else
        {
            Guard.NotNullOrWhiteSpace(leftColumn);
            Guard.NotNullOrWhiteSpace(rightColumn);
            if (leftAlias is not null
                && leftAlias != rootAlias
                && !this.joins.Any(join => string.Equals(join.Alias, leftAlias, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("The left alias must refer to the source or a previous join.", nameof(leftAlias));
            }

            left = new ColumnReference(leftColumn, leftAlias ?? rootAlias);
            right = new ColumnReference(rightColumn, alias);
        }

        this.alias = rootAlias;
        this.forceAlias = true;
        this.AddJoin(new JoinClause(keyword, new TableName(table), alias, left, right));
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Distinct()
    {
        this.distinct = true;
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder GroupBy(params string[] columns)
    {
        Guard.NotNull(columns);
        this.AddGroupBy(columns.Select(column => new ColumnReference(column)).ToArray());
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Select(AggregateFunction function, string? column = null, string? alias = null)
    {
        this.AddAggregate(function, column is null ? null : new ColumnReference(column), alias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Having(
        AggregateFunction function,
        WhereOperator @operator,
        object? value,
        string? column = null,
        object? upperBound = null)
    {
        this.AddHaving(function, column is null ? null : new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Having(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.AddHaving(new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereColumns(
        string leftColumn,
        WhereOperator @operator,
        string rightColumn,
        string? leftAlias = null,
        string? rightAlias = null)
    {
        this.conditions.WhereColumns(leftColumn, @operator, rightColumn, leftAlias, rightAlias);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, false, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhereExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, false, true);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder WhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, true, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, true, true);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrderBy(string column)
    {
        this.AddOrderBy(new ColumnReference(column), SortDirection.Ascending);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrderByDescending(string column)
    {
        this.AddOrderBy(new ColumnReference(column), SortDirection.Descending);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        this.conditions.AndWhere(configure);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        this.conditions.OrWhere(configure);
        return this;
    }

    /// <inheritdoc />
    public ISelectQueryBuilder Limit(int count)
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
    public ISelectQueryBuilder Offset(int count)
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
    public ISelectQueryBuilder Union(Action<ISelectQueryBuilder> configure)
    {
        return this.AddUnion(configure, all: false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder UnionAll(Action<ISelectQueryBuilder> configure)
    {
        return this.AddUnion(configure, all: true);
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return this.context.BuildSelect(this.Snapshot());
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.context.BuildSelectPlan(this.Snapshot());
    }

    /// <summary>
    /// Creates and validates a query state snapshot, resolving typed projection aliases.
    /// </summary>
    /// <param name="forExists">Whether to validate the query for use in an EXISTS predicate.</param>
    /// <param name="resolveProjectionAlias">Resolves model types to source aliases for typed projections.</param>
    /// <param name="projection">An optional projection that replaces the selected columns.</param>
    /// <returns>The validated query state.</returns>
    internal QueryState Snapshot(
        bool forExists = false,
        Func<Type, string>? resolveProjectionAlias = null,
        IReadOnlyList<SqlExpression>? projection = null)
    {
        if (this.table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        var conditions = this.conditions.Terms.ToArray();
        if (this.correlation is not null)
        {
            conditions = conditions.Length == 0
                ? [new WhereTerm(false, this.correlation)]
                : [new WhereTerm(false, this.correlation), new WhereTerm(false, new WherePredicateGroup(conditions))];
        }

        List<WhereTerm>? exclusions = null;
        foreach (var join in this.joins)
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

        var columns = (projection ?? this.columns).Select(expression =>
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
                    ArithmeticUnary item => new ArithmeticUnary(item.Operator, ResolveArithmetic(item.Operand)),
                    ArithmeticCast item => new ArithmeticCast(ResolveArithmetic(item.Operand), item.Type),
                    ArithmeticFunction item => new ArithmeticFunction(item.Name, item.Arguments.Select(ResolveArithmetic).ToArray()),
                    ArithmeticCoalesce item => new ArithmeticCoalesce(ResolveArithmetic(item.Left), ResolveArithmetic(item.Right)),
                    ArithmeticConditional item => new ArithmeticConditional(
                        ResolveArithmetic(item.Test), ResolveArithmetic(item.IfTrue), ResolveArithmetic(item.IfFalse)),
                    ArithmeticValue => node,
                    _ => throw new InvalidOperationException("Unknown arithmetic expression."),
                };
            }

            return expression with
            {
                Column = expression.Column is null ? null : ResolveColumn(expression.Column),
                Arithmetic = expression.Arithmetic is null ? null : ResolveArithmetic(expression.Arithmetic),
            };
        }).ToArray();
        var hasJoinsOrCorrelation = this.forceAlias || this.joins.Count > 0
            || QueryStateValidator.HasCorrelation(this.conditions.Terms);
        var query = new QueryState(
            this.table,
            this.alias,
            hasJoinsOrCorrelation || columns.Any(column => column.SubqueryCorrelated),
            this.distinct,
            columns,
            this.joins.ToArray(),
            conditions,
            this.groupBy.ToArray(),
            this.having.Terms.ToArray(),
            this.orderBy.ToArray(),
            this.source,
            this.limit,
            this.offset,
            this.unions.ToArray(),
            this.ctes.ToArray());
        QueryStateValidator.Validate(query, forExists, this.context.Dialect);
        return query;
    }

    /// <summary>Sets the source to a CTE defined on this query.</summary>
    /// <param name="name">The CTE name.</param>
    /// <param name="alias">The SQL source alias.</param>
    internal void FromCte(string name, string alias)
    {
        Guard.NotNullOrWhiteSpace(name);
        if (!this.ctes.Any(cte => string.Equals(cte.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"CTE '{name}' must be defined before it can be used as the source.");
        }

        this.From(name, alias);
    }

    /// <summary>Adds a validated SELECT state as a UNION branch.</summary>
    /// <param name="query">The branch query.</param>
    /// <param name="all">Whether to preserve duplicate rows.</param>
    internal void AddUnion(QueryState query, bool all)
    {
        this.unions.Add(new UnionQuery(query, all));
    }

    /// <summary>
    /// Sets the source table and optional alias.
    /// </summary>
    /// <param name="table">The name of the source table.</param>
    /// <param name="alias">The SQL alias, if any.</param>
    internal void SetTable(TableName table, string? alias)
    {
        if (alias is not null)
        {
            Guard.NotNullOrWhiteSpace(alias);
        }

        this.ValidateSourceNotSpecified();
        this.table = table;
        this.alias = alias;
        this.source = null;
    }

    /// <summary>
    /// Sets a derived table as the query source.
    /// </summary>
    /// <param name="source">The SELECT query used as a derived table.</param>
    /// <param name="alias">The SQL alias, if any.</param>
    internal void SetSource(QueryState source, string alias)
    {
        this.ValidateSourceNotSpecified();
        this.table = new TableName(alias);
        this.alias = alias;
        this.source = source;
        this.sourceSpecified = true;
        this.forceAlias = true;
    }

    /// <summary>Rejects replacement of an explicit source or a source with joins.</summary>
    internal void ValidateSourceNotSpecified()
    {
        if (this.joins.Count > 0)
        {
            throw new InvalidOperationException("The source cannot be changed after adding joins.");
        }

        if (this.sourceSpecified)
        {
            throw new InvalidOperationException("The source can only be specified once per query.");
        }
    }

    /// <summary>
    /// Replaces the most recent join's table with a derived table.
    /// </summary>
    /// <param name="source">The SELECT query used as a derived table.</param>
    internal void SetLastJoinSource(QueryState source)
    {
        this.joins[this.joins.Count - 1] = this.joins[this.joins.Count - 1] with { Source = source };
    }

    /// <summary>
    /// Resolves and validates the SQL keyword for a join type.
    /// </summary>
    /// <param name="type">The requested join type.</param>
    /// <returns>The SQL join keyword.</returns>
    internal string JoinKeyword(JoinType type)
    {
        var keyword = type switch
        {
            JoinType.Inner => "INNER",
            JoinType.Left => "LEFT",
            JoinType.Right => "RIGHT",
            JoinType.Full => "FULL",
            JoinType.Cross => "CROSS",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown join type."),
        };
        if (this.context.Dialect is IJoinTypeDialect dialect && !dialect.SupportsJoin(type))
        {
            throw new NotSupportedException($"The SQL dialect does not support {keyword} JOIN.");
        }

        return keyword;
    }

    /// <summary>
    /// Adds columns to the selection.
    /// </summary>
    /// <param name="columns">The column references to add.</param>
    internal void AddColumns(ColumnReference[] columns)
    {
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column.Name);
        }

        this.columns.AddRange(columns.Select(column => new SqlExpression(column)));
    }

    /// <summary>
    /// Adds an expression to the selection.
    /// </summary>
    /// <param name="expression">The SQL expression to select.</param>
    internal void AddExpression(SqlExpression expression)
    {
        this.columns.Add(expression);
    }

    /// <summary>Adds a validated JSON text projection without changing existing selections on failure.</summary>
    /// <param name="column">The JSON column reference.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="alias">The output column name.</param>
    internal void AddJsonText(ColumnReference column, string path, string alias)
    {
        Guard.NotNullOrWhiteSpace(alias);
        this.AddExpression(JsonExpressions.Text(column, path, this.context.Dialect, alias));
    }

    /// <summary>
    /// Adds an aggregate expression to the selection.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="column">The column reference to use.</param>
    /// <param name="alias">The SQL alias, if any.</param>
    internal void AddAggregate(AggregateFunction function, ColumnReference? column, string? alias)
    {
        this.columns.Add(AggregateExpression.Create(function, column, alias));
    }

    /// <summary>
    /// Adds a condition to the HAVING clause.
    /// </summary>
    /// <param name="function">The SQL aggregate function.</param>
    /// <param name="column">The column reference to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    internal void AddHaving(AggregateFunction function, ColumnReference? column, WhereOperator @operator, object? value, object? upperBound)
    {
        this.having.AddPredicate(WhereCondition.Create(
            AggregateExpression.Create(function, column),
            @operator,
            value,
            upperBound));
    }

    /// <summary>
    /// Adds a condition to the HAVING clause.
    /// </summary>
    /// <param name="column">The column reference to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    internal void AddHaving(ColumnReference column, WhereOperator @operator, object? value, object? upperBound)
    {
        this.having.AddPredicate(WhereCondition.Create(column, @operator, value, upperBound));
    }

    /// <summary>
    /// Adds columns to the GROUP BY clause.
    /// </summary>
    /// <param name="columns">The column references to add.</param>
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

        this.groupBy.AddRange(columns);
    }

    /// <summary>
    /// Adds a column condition to the WHERE clause.
    /// </summary>
    /// <param name="column">The column reference to use.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="upperBound">The upper bound for a range comparison, when applicable.</param>
    /// <param name="isOr">Whether to combine the condition with the preceding conditions using OR.</param>
    internal void AddCondition(ColumnReference column, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        this.conditions.AddCondition(column, @operator, value, upperBound, isOr);
    }

    /// <summary>
    /// Adds a parenthesized group to the WHERE clause.
    /// </summary>
    /// <param name="group">The condition group to add.</param>
    /// <param name="isOr">Whether to combine the condition with the preceding conditions using OR.</param>
    internal void AddGroup(WhereGroup group, bool isOr)
    {
        this.conditions.AddGroup(group, isOr);
    }

    /// <summary>
    /// Adds a predicate to the WHERE clause.
    /// </summary>
    /// <param name="predicate">The predicate to add.</param>
    /// <param name="isOr">Whether to combine the condition with the preceding conditions using OR.</param>
    internal void AddPredicate(WherePredicate predicate, bool isOr = false)
    {
        this.conditions.AddPredicate(predicate, isOr);
    }

    /// <summary>
    /// Sets the outer-column correlation for an EXISTS subquery.
    /// </summary>
    /// <param name="correlation">The predicate comparing the outer and inner columns.</param>
    internal void SetCorrelation(WhereColumnsPredicate correlation)
    {
        this.correlation = correlation;
        this.forceAlias = true;
    }

    /// <summary>
    /// Adds a join to the query.
    /// </summary>
    /// <param name="join">The join clause to add.</param>
    internal void AddJoin(JoinClause join)
    {
        this.joins.Add(join);
    }

    /// <summary>
    /// Adds a column and direction to the ORDER BY clause.
    /// </summary>
    /// <param name="column">The column reference to use.</param>
    /// <param name="direction">The sort direction.</param>
    internal void AddOrderBy(ColumnReference column, SortDirection direction)
    {
        this.AddOrderBy(new SqlExpression(column), direction);
    }

    /// <summary>Adds a SQL expression and direction to the ORDER BY clause.</summary>
    /// <param name="expression">The expression to order by.</param>
    /// <param name="direction">The sort direction.</param>
    internal void AddOrderBy(SqlExpression expression, SortDirection direction)
    {
        if (expression.Column is { } column)
        {
            Guard.NotNullOrWhiteSpace(column.Name);
        }

        var keyword = direction switch
        {
            SortDirection.Ascending => "ASC",
            SortDirection.Descending => "DESC",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown sort direction."),
        };
        this.orderBy.Add((expression, keyword));
    }

    private ISelectQueryBuilder AddUnion(Action<ISelectQueryBuilder> configure, bool all)
    {
        Guard.NotNull(configure);
        var branch = new StringSelectQueryBuilder(this.context);
        configure(branch);
        this.AddUnion(branch.Snapshot(), all);
        return this;
    }

    private ISelectQueryBuilder AddCte(string name, Action<ISelectQueryBuilder> configure, bool recursive)
    {
        Guard.NotNullOrWhiteSpace(name);
        Guard.NotNull(configure);
        if (this.ctes.Any(cte => string.Equals(cte.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("CTE names must be unique within a query.", nameof(name));
        }

        var cte = new StringSelectQueryBuilder(this.context);
        configure(cte);
        this.ctes.Add(new CteClause(name, cte.Snapshot(), recursive));
        return this;
    }

    /// <summary>
    /// Adds an EXISTS or NOT EXISTS predicate to the WHERE clause.
    /// </summary>
    /// <param name="configure">The callback that configures the subquery.</param>
    /// <param name="negated">Whether to add a NOT EXISTS predicate instead of EXISTS.</param>
    /// <param name="isOr">Whether to combine the condition with the preceding conditions using OR.</param>
    /// <returns>The current query builder.</returns>
    private ISelectQueryBuilder AddExists(Action<ISelectQueryBuilder> configure, bool negated, bool isOr)
    {
        this.AddPredicate(ExistsPredicateFactory.Create(configure, negated, this.context), isOr);
        return this;
    }
}
