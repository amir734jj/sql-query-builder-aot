namespace SqlQueryBuilderAot.Enums;

/// <summary>
/// Specifies an SQL aggregate function.
/// </summary>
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
    Max
}

/// <summary>
/// Specifies the ordering direction for an SQL expression.
/// </summary>
public enum SortDirection
{
    /// <summary>
    /// Orders values ascending using <c>ASC</c>.
    /// </summary>
    Ascending,
    /// <summary>
    /// Orders values descending using <c>DESC</c>.
    /// </summary>
    Descending
}

/// <summary>
/// Specifies the kind of SQL join.
/// </summary>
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
    Cross
}

/// <summary>
/// Specifies whether an outer join includes matched rows.
/// </summary>
public enum JoinInclusivity
{
    /// <summary>
    /// Keeps the standard join result, including matched rows.
    /// </summary>
    Inclusive,
    /// <summary>
    /// Keeps only unmatched rows for a left, right, or full outer join.
    /// </summary>
    Exclusive
}

/// <summary>
/// Specifies an operator for an SQL condition.
/// </summary>
public enum WhereOperator
{
    /// <summary>
    /// Compares for equality using <c>=</c>, or <c>IS NULL</c> for a null value.
    /// </summary>
    Equal,
    /// <summary>
    /// Compares for inequality using <c>&lt;&gt;</c>, or <c>IS NOT NULL</c> for a null value.
    /// </summary>
    NotEqual,
    /// <summary>
    /// Tests whether a value is greater using <c>&gt;</c>.
    /// </summary>
    GreaterThan,
    /// <summary>
    /// Tests whether a value is greater than or equal using <c>&gt;=</c>.
    /// </summary>
    GreaterThanOrEqual,
    /// <summary>
    /// Tests whether a value is less using <c>&lt;</c>.
    /// </summary>
    LessThan,
    /// <summary>
    /// Tests whether a value is less than or equal using <c>&lt;=</c>.
    /// </summary>
    LessThanOrEqual,
    /// <summary>
    /// Matches a string pattern using <c>LIKE</c>.
    /// </summary>
    Like,
    /// <summary>
    /// Tests membership in a set using <c>IN</c>.
    /// </summary>
    In,
    /// <summary>
    /// Tests an inclusive range using <c>BETWEEN</c>.
    /// </summary>
    Between,
    /// <summary>
    /// Tests for null using <c>IS NULL</c>.
    /// </summary>
    IsNull,
    /// <summary>
    /// Tests for a non-null value using <c>IS NOT NULL</c>.
    /// </summary>
    IsNotNull
}
