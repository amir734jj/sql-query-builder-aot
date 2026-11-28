namespace SqlQueryBuilderAot;

internal sealed record QueryState(
    string Table, string? Alias, bool Qualify, bool Distinct,
    SqlExpression[] Columns, JoinClause[] Joins, WhereTerm[] Conditions,
    ColumnReference[] GroupBy, WhereTerm[] Having,
    (ColumnReference Column, string Direction)[] OrderBy);
