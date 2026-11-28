using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

namespace SqlQueryBuilderAot.Models;

internal sealed record ColumnReference(string Name, string? Alias = null, Type? ProjectionSource = null);

internal sealed record SqlExpression(ColumnReference? Column, AggregateFunction? Aggregate = null, string? Alias = null,
    ArithmeticExpression? Arithmetic = null, QueryState? Subquery = null, bool SubqueryCorrelated = false);

internal abstract record ArithmeticExpression;
internal sealed record ArithmeticColumn(ColumnReference Column) : ArithmeticExpression;
internal sealed record ArithmeticValue(object? Value) : ArithmeticExpression;
internal sealed record ArithmeticBinary(string Operator, ArithmeticExpression Left, ArithmeticExpression Right) : ArithmeticExpression;
internal sealed record ArithmeticUnary(string Operator, ArithmeticExpression Operand) : ArithmeticExpression;
internal sealed record ArithmeticCast(ArithmeticExpression Operand, ColumnType Type) : ArithmeticExpression;
internal sealed record ArithmeticFunction(string Name, ArithmeticExpression Operand) : ArithmeticExpression;
internal sealed record ArithmeticCoalesce(ArithmeticExpression Left, ArithmeticExpression Right) : ArithmeticExpression;
internal sealed record ArithmeticConditional(ArithmeticExpression Test, ArithmeticExpression IfTrue, ArithmeticExpression IfFalse) : ArithmeticExpression;

internal abstract record WherePredicate;

internal sealed record WherePredicateGroup(WhereTerm[] Terms) : WherePredicate;

internal sealed record WhereTerm(bool IsOr, WherePredicate Predicate);

internal sealed record WhereColumnsPredicate(ColumnReference Left, string Keyword, ColumnReference Right) : WherePredicate;

internal sealed record WhereExistsPredicate(QueryState Query, bool Negated, bool Correlated) : WherePredicate;

internal sealed record WhereSubqueryPredicate(ColumnReference Column, string Keyword, QueryState Query, bool Correlated = false) : WherePredicate;

internal sealed record JoinClause(
    string Keyword, string Table, string Alias, ColumnReference? Left, ColumnReference? Right,
    WherePredicate? Exclusion = null, QueryState? Source = null);

