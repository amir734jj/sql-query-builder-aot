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
    public ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, false);
    }

    public ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, false, true);
    }

    public ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, false);
    }

    public ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return AddExists(configure, on, true, true);
    }

    private ISelectQueryBuilder<T> AddExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on, bool negated, bool isOr)
    {
        _builder.AddPredicate(ExistsPredicateFactory.Create(configure, on, GetAlias, negated, _context), isOr);
        return this;
    }

    internal void AddCorrelation(ColumnReference left, ColumnReference right)
    {
        _builder.SetCorrelation(ExistsPredicateFactory.Compare(left, WhereOperator.Equal, right));
    }

    internal QueryState Snapshot()
    {
        return _builder.Snapshot(forExists: true, resolveProjectionAlias: GetAlias);
    }
}
