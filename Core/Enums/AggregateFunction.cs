// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the AggregateFunction value.</summary>
public enum AggregateFunction
{
    /// <summary>
    /// Counts rows or non-null values using <c>COUNT</c>.
    /// </summary>
    Count,

    /// <summary>
    /// Sums values using <c>SUM</c>.
    /// </summary>
    Sum,

    /// <summary>
    /// Computes the average using <c>AVG</c>.
    /// </summary>
    Average,

    /// <summary>
    /// Finds the minimum using <c>MIN</c>.
    /// </summary>
    Min,

    /// <summary>
    /// Finds the maximum using <c>MAX</c>.
    /// </summary>
    Max,

    /// <summary>
    /// Counts distinct non-null values using <c>COUNT(DISTINCT column)</c>.
    /// </summary>
    CountDistinct,
}
