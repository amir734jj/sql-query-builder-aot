// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the WhereGroup value.</summary>
internal sealed class WhereGroup : IWhereGroup
{
    private readonly QueryBuilderContext context;

    private readonly List<WhereTerm> terms = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="WhereGroup"/> class.
    /// Initializes a condition group with the shared query context.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal WhereGroup(QueryBuilderContext context)
    {
        this.context = context;
    }

    /// <summary>Gets the Terms value.</summary>
    internal IReadOnlyList<WhereTerm> Terms => this.terms;

    /// <inheritdoc />
    public IWhereGroup WhereJsonText(
        string column, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false, string? sourceAlias = null)
    {
        if (sourceAlias is not null)
        {
            Guard.NotNullOrWhiteSpace(sourceAlias);
        }

        this.AddJsonCondition(new ColumnReference(column, sourceAlias), path, @operator, value, upperBound, or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereSubquery(string column, WhereOperator @operator, Action<ISelectQueryBuilder> configure, bool or = false)
    {
        Guard.NotNullOrWhiteSpace(column);
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, this.context));
        this.AddPredicate(new WhereSubqueryPredicate(new ColumnReference(column), keyword, source), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereInSubquery(string column, Action<ISelectQueryBuilder> configure, bool negated = false, bool or = false)
    {
        Guard.NotNullOrWhiteSpace(column);
        var source = SubqueryFactory.SingleColumn(SubqueryFactory.Create(configure, this.context));
        this.AddPredicate(new WhereSubqueryPredicate(new ColumnReference(column), negated ? "NOT IN" : "IN", source), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereColumns(
        string leftColumn,
        WhereOperator @operator,
        string rightColumn,
        string? leftAlias = null,
        string? rightAlias = null)
    {
        this.AddPredicate(ExistsPredicateFactory.Compare(
            new ColumnReference(leftColumn, leftAlias), @operator, new ColumnReference(rightColumn, rightAlias)));
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup WhereExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, false, false);
    }

    /// <inheritdoc />
    public IWhereGroup OrWhereExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, false, true);
    }

    /// <inheritdoc />
    public IWhereGroup WhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, true, false);
    }

    /// <inheritdoc />
    public IWhereGroup OrWhereNotExists(Action<ISelectQueryBuilder> configure)
    {
        return this.AddExists(configure, true, true);
    }

    /// <inheritdoc />
    public IWhereGroup Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AndWhere(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.AddCondition(new ColumnReference(column), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.AddCondition(new ColumnReference(column), @operator, value, upperBound, true);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup Where(Action<IWhereGroup> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    public IWhereGroup AndWhere(Action<IWhereGroup> configure)
    {
        return this.ConfigureGroup(configure, false);
    }

    /// <inheritdoc />
    public IWhereGroup OrWhere(Action<IWhereGroup> configure)
    {
        return this.ConfigureGroup(configure, true);
    }

    /// <summary>
    /// Adds a column condition to the group.
    /// </summary>
    /// <param name="column">The column value.</param>
    /// <param name="operator">The SQL comparison operator.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <param name="isOr">The is or value.</param>
    internal void AddCondition(ColumnReference column, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        this.terms.Add(new WhereTerm(isOr, WhereCondition.Create(column, @operator, value, upperBound)));
    }

    /// <summary>Adds a validated JSON text predicate.</summary>
    /// <param name="column">The JSON column reference.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The string value, collection, or lower bound.</param>
    /// <param name="upperBound">The upper string bound.</param>
    /// <param name="isOr">Whether to combine using OR.</param>
    internal void AddJsonCondition(
        ColumnReference column, string path, WhereOperator @operator, object? value, object? upperBound, bool isOr = false)
    {
        this.AddPredicate(JsonExpressions.Condition(column, path, @operator, value, upperBound, this.context.Dialect), isOr);
    }

    /// <summary>
    /// Adds a predicate to the group with the specified logical connector.
    /// </summary>
    /// <param name="predicate">The predicate value.</param>
    /// <param name="isOr">The is or value.</param>
    internal void AddPredicate(WherePredicate predicate, bool isOr = false)
    {
        if (this.context.Dialect is IDialectCapabilities { SupportsLimitedInSubquery: false }
            && predicate is WhereSubqueryPredicate { Keyword: "IN" or "NOT IN", Query.Limit: not null })
        {
            throw new NotSupportedException("The SQL dialect does not support LIMIT in IN or NOT IN subqueries.");
        }

        this.terms.Add(new WhereTerm(isOr, predicate));
    }

    /// <summary>
    /// Adds a nonempty nested condition group.
    /// </summary>
    /// <param name="group">The group value.</param>
    /// <param name="isOr">The is or value.</param>
    internal void AddGroup(WhereGroup group, bool isOr)
    {
        if (group.Terms.Count == 0)
        {
            throw new ArgumentException("A WHERE group must contain at least one condition.", nameof(group));
        }

        this.terms.Add(new WhereTerm(isOr, new WherePredicateGroup(group.Terms.ToArray())));
    }

    /// <summary>
    /// Adds an EXISTS or NOT EXISTS predicate to the group.
    /// </summary>
    /// <param name="configure">The configure value.</param>
    /// <param name="negated">The negated value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <returns>The operation result.</returns>
    private IWhereGroup AddExists(Action<ISelectQueryBuilder> configure, bool negated, bool isOr)
    {
        this.AddPredicate(ExistsPredicateFactory.Create(configure, negated, this.context), isOr);
        return this;
    }

    /// <summary>
    /// Configures and adds a nested condition group.
    /// </summary>
    /// <param name="configure">The configure value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <returns>The operation result.</returns>
    private IWhereGroup ConfigureGroup(Action<IWhereGroup> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup(this.context);
        configure(group);
        this.AddGroup(group, isOr);
        return this;
    }
}
