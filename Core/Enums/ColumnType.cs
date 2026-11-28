// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>
/// Specifies a portable column type mapped to SQL by the selected dialect.
/// </summary>
public enum ColumnType
{
    /// <summary>
    /// A small signed integer.
    /// </summary>
    SmallInt,

    /// <summary>
    /// A signed integer.
    /// </summary>
    Integer,

    /// <summary>
    /// A large signed integer.
    /// </summary>
    BigInt,

    /// <summary>
    /// A single-precision floating-point number.
    /// </summary>
    Real,

    /// <summary>
    /// A double-precision floating-point number.
    /// </summary>
    Double,

    /// <summary>
    /// A fixed-point decimal number.
    /// </summary>
    Decimal,

    /// <summary>
    /// A Boolean value.
    /// </summary>
    Boolean,

    /// <summary>
    /// A character string.
    /// </summary>
    Text,

    /// <summary>
    /// Binary data.
    /// </summary>
    Binary,

    /// <summary>
    /// A globally unique identifier.
    /// </summary>
    Guid,

    /// <summary>
    /// A calendar date without a time.
    /// </summary>
    Date,

    /// <summary>
    /// A time of day without a date.
    /// </summary>
    Time,

    /// <summary>
    /// A date and time without an offset.
    /// </summary>
    Timestamp,

    /// <summary>
    /// A date and time with a time zone or offset.
    /// </summary>
    TimestampWithTimeZone,

    /// <summary>
    /// A duration or interval.
    /// </summary>
    Interval,
}
