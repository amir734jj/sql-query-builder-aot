// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Json;

/// <summary>Gets or sets the SqlExpression value.</summary>
/// <param name="Column">The column value.</param>
/// <param name="Aggregate">The aggregate value.</param>
/// <param name="Alias">The alias value.</param>
/// <param name="Arithmetic">The arithmetic value.</param>
/// <param name="Subquery">The subquery value.</param>
/// <param name="SubqueryCorrelated">The subquery correlated value.</param>
/// <param name="JsonPath">An optional portable JSON text extraction path.</param>
/// <param name="IsWildcard">Whether this is a wildcard projection.</param>
/// <param name="RawSql">An optional explicitly supplied SQL fragment.</param>
internal sealed record SqlExpression(
    ColumnReference? Column,
    AggregateFunction? Aggregate = null,
    string? Alias = null,
    ArithmeticExpression? Arithmetic = null,
    QueryState? Subquery = null,
    bool SubqueryCorrelated = false,
    string? JsonPath = null,
    bool IsWildcard = false,
    RawSqlFragment? RawSql = null);
