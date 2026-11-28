using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed partial class TypedSelectQueryBuilder<T>
{
    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, true);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, false);
    }

    /// <inheritdoc />
    public ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, true);
    }

    /// <summary>
    /// Adds a typed EXISTS or NOT EXISTS predicate to the query.
    /// </summary>
    private ISelectQueryBuilder<T> AddExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on, bool negated, bool isOr)
    {
        _builder.AddPredicate(ExistsPredicateFactory.Create(configure, on, GetAlias, negated, _context), isOr);
        return this;
    }

    /// <summary>
    /// Adds a correlation between the outer and inner queries.
    /// </summary>
    internal void AddCorrelation(ColumnReference left, ColumnReference right)
    {
        _builder.SetCorrelation(ExistsPredicateFactory.Compare(left, WhereOperator.Equal, right));
    }

    /// <summary>
    /// Creates a validated snapshot for an EXISTS subquery.
    /// </summary>
    internal QueryState Snapshot()
    {
        return _builder.Snapshot(forExists: true, resolveProjectionAlias: GetAlias);
    }

    /// <summary>
    /// Creates a validated snapshot for a subquery with an explicit selection.
    /// </summary>
    internal QueryState SnapshotQuery()
    {
        return _builder.Snapshot(resolveProjectionAlias: GetAlias);
    }
}
