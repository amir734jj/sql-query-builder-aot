// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Queries;

using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Joins;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;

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
/// <param name="OrderBy">The ordering expressions and directions.</param>
/// <param name="Source">The optional derived source query.</param>
/// <param name="Limit">The optional maximum row count.</param>
/// <param name="Offset">The optional number of rows to skip.</param>
/// <param name="Unions">The optional UNION branches.</param>
/// <param name="Ctes">The common table expressions attached to this query.</param>
internal sealed record QueryState(
    TableName Table,
    string? Alias,
    bool Qualify,
    bool Distinct,
    SqlExpression[] Columns,
    JoinClause[] Joins,
    WhereTerm[] Conditions,
    ColumnReference[] GroupBy,
    WhereTerm[] Having,
    (SqlExpression Expression, string Direction)[] OrderBy,
    QueryState? Source = null,
    int? Limit = null,
    int? Offset = null,
    UnionQuery[]? Unions = null,
    CteClause[]? Ctes = null);
