// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Queries;

/// <content>Provides EXISTS operations for a type-mapped SQL SELECT builder.</content>
internal partial class TypedSelectQueryBuilder<T>
{
    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, false, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, false, true);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, true, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, true, true);
    }

    /// <summary>
    /// Adds a correlation between the outer and inner queries.
    /// </summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    internal void AddCorrelation(ColumnReference left, ColumnReference right)
    {
        this.builder.SetCorrelation(ExistsPredicateFactory.Compare(left, WhereOperator.Equal, right));
    }

    /// <summary>
    /// Creates a validated snapshot for an EXISTS subquery.
    /// </summary>
    /// <returns>The operation result.</returns>
    internal QueryState Snapshot()
    {
        return this.builder.Snapshot(forExists: true, resolveProjectionAlias: this.GetAlias);
    }

    /// <summary>
    /// Creates a validated snapshot for a subquery with an explicit selection.
    /// </summary>
    /// <returns>The operation result.</returns>
    internal QueryState SnapshotQuery()
    {
        return this.builder.Snapshot(resolveProjectionAlias: this.GetAlias);
    }

    /// <summary>
    /// Adds a typed EXISTS or NOT EXISTS predicate to the query.
    /// </summary>
    /// <param name="configure">The configure value.</param>
    /// <param name="on">The on value.</param>
    /// <param name="negated">The negated value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <typeparam name="TInner">The tinner type.</typeparam>
    /// <returns>The operation result.</returns>
    private ISelectQueryBuilder<T> AddExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on, bool negated, bool isOr)
    {
        this.builder.AddPredicate(ExistsPredicateFactory.Create(configure, on, this.GetAlias, negated, this.context), isOr);
        return this;
    }
}
