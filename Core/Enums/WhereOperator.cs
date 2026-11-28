// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the WhereOperator value.</summary>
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
    IsNotNull,
}
