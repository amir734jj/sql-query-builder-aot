// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the JoinInclusivity value.</summary>
public enum JoinInclusivity
{
    /// <summary>
    /// Keeps the standard join result, including matched rows.
    /// </summary>
    Inclusive,

    /// <summary>
    /// Keeps only unmatched rows for a left, right, or full outer join.
    /// </summary>
    Exclusive,
}
