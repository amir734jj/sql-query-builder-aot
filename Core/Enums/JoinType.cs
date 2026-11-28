// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the JoinType value.</summary>
public enum JoinType
{
    /// <summary>
    /// Returns matching rows from both sides using <c>INNER JOIN</c>.
    /// </summary>
    Inner,

    /// <summary>
    /// Includes unmatched left-side rows using <c>LEFT JOIN</c>.
    /// </summary>
    Left,

    /// <summary>
    /// Includes unmatched right-side rows using <c>RIGHT JOIN</c>.
    /// </summary>
    Right,

    /// <summary>
    /// Includes unmatched rows from both sides using <c>FULL JOIN</c>.
    /// </summary>
    Full,

    /// <summary>
    /// Combines each left-side row with each right-side row using <c>CROSS JOIN</c>.
    /// </summary>
    Cross,
}
