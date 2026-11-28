using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace SqlQueryBuilderAot;

internal sealed partial class TypedSelectQueryBuilder<T>
{
    public ISelectQueryBuilder<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null) =>
        AddExists(configure, on, false, false);

    public ISelectQueryBuilder<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null) =>
        AddExists(configure, on, false, true);

    public ISelectQueryBuilder<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null) =>
        AddExists(configure, on, true, false);

    public ISelectQueryBuilder<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null) =>
        AddExists(configure, on, true, true);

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

    internal QueryState Snapshot() => _builder.Snapshot(forExists: true);
}
