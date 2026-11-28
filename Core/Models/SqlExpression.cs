// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the SqlExpression value.</summary>
/// <param name="Column">The column value.</param>
/// <param name="Aggregate">The aggregate value.</param>
/// <param name="Alias">The alias value.</param>
/// <param name="Arithmetic">The arithmetic value.</param>
/// <param name="Subquery">The subquery value.</param>
/// <param name="SubqueryCorrelated">The subquery correlated value.</param>
internal sealed record SqlExpression(
    ColumnReference? Column,
    AggregateFunction? Aggregate = null,
    string? Alias = null,
    ArithmeticExpression? Arithmetic = null,
    QueryState? Subquery = null,
    bool SubqueryCorrelated = false);
