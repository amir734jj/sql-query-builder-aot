using SqlQueryBuilderAot.Models;

namespace SqlQueryBuilderAot.States;

internal sealed record QueryState(
    string Table, string? Alias, bool Qualify, bool Distinct,
    SqlExpression[] Columns, JoinClause[] Joins, WhereTerm[] Conditions,
    ColumnReference[] GroupBy, WhereTerm[] Having,
    (ColumnReference Column, string Direction)[] OrderBy,
    QueryState? Source = null);
