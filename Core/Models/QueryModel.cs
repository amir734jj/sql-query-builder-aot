using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

namespace SqlQueryBuilderAot.Models;

internal sealed record ColumnReference(string Name, string? Alias = null);

internal sealed record SqlExpression(ColumnReference? Column, AggregateFunction? Aggregate = null, string? Alias = null);

internal abstract record WherePredicate;

internal sealed record WherePredicateGroup(WhereTerm[] Terms) : WherePredicate;

internal sealed record WhereTerm(bool IsOr, WherePredicate Predicate);

internal sealed record WhereColumnsPredicate(ColumnReference Left, string Keyword, ColumnReference Right) : WherePredicate;

internal sealed record WhereExistsPredicate(QueryState Query, bool Negated, bool Correlated) : WherePredicate;

internal sealed record JoinClause(
    string Keyword, string Table, string Alias, ColumnReference? Left, ColumnReference? Right,
    WherePredicate? Exclusion = null);

