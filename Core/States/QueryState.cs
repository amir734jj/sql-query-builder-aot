// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States;

using SqlQueryBuilderAot.Models;

/// <summary>
/// Captures a SELECT query for validation and rendering.
/// </summary>
/// <param name="Table">The source table name.</param>
/// <param name="Alias">The optional source alias.</param>
/// <param name="Qualify">Whether column references require source aliases.</param>
/// <param name="Distinct">Whether the selection is distinct.</param>
/// <param name="Columns">The selected expressions.</param>
/// <param name="Joins">The joins applied to the source.</param>
/// <param name="Conditions">The WHERE conditions.</param>
/// <param name="GroupBy">The grouping columns.</param>
/// <param name="Having">The HAVING conditions.</param>
/// <param name="OrderBy">The ordering columns and directions.</param>
/// <param name="Source">The optional derived source query.</param>
internal sealed record QueryState(
    string Table,
    string? Alias,
    bool Qualify,
    bool Distinct,
    SqlExpression[] Columns,
    JoinClause[] Joins,
    WhereTerm[] Conditions,
    ColumnReference[] GroupBy,
    WhereTerm[] Having,
    (ColumnReference Column, string Direction)[] OrderBy,
    QueryState? Source = null);
