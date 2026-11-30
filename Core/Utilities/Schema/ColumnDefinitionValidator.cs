// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Schema;

using System.Globalization;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the ColumnDefinitionValidator value.</summary>
internal static class ColumnDefinitionValidator
{
    /// <summary>
    /// Validates a column name and its type options.
    /// </summary>
    /// <param name="column">The column value.</param>
    internal static void Validate(ColumnDefinition column)
    {
        Guard.NotNullOrWhiteSpace(column.Name);
        ValidateType(column.Type, column.Length, column.Precision, column.Scale);
    }

    /// <summary>
    /// Validates portable column type, length, precision, and scale options.
    /// </summary>
    /// <param name="type">The type value.</param>
    /// <param name="length">The length value.</param>
    /// <param name="precision">The precision value.</param>
    /// <param name="scale">The scale value.</param>
    internal static void ValidateType(ColumnType type, int? length, int? precision, int? scale)
    {
        if (!Enum.IsDefined(typeof(ColumnType), type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown column type.");
        }

        if (length is not null && (type != ColumnType.Text || length <= 0))
        {
            throw new ArgumentException("A positive length is supported only for text columns.", nameof(length));
        }

        if ((precision is not null || scale is not null)
            && (type != ColumnType.Decimal || precision is null
                || precision is < 1 or > 1000 || scale is < 0 || scale > precision))
        {
            throw new ArgumentException("Decimal precision must be 1..1000 and scale must be 0..precision.", nameof(precision));
        }
    }

    /// <summary>
    /// Validates a column default against its type and nullability.
    /// </summary>
    /// <param name="column">The column value.</param>
    /// <param name="primaryKey">The primary key value.</param>
    internal static void ValidateDefault(ColumnDefinition column, bool primaryKey)
    {
        var value = column.DefaultValue;
        if (value is null or DBNull)
        {
            if (!column.Nullable || primaryKey)
            {
                throw new ArgumentException($"Column '{column.Name}' cannot default to NULL.");
            }

            return;
        }

        var integral = value is sbyte or byte or short or ushort or int or uint or long or ulong or Enum;
        var numeric = integral || value is decimal or float or double || PlatformScalarTypes.IsHalf(value.GetType());
        var valid = column.Type switch
        {
            ColumnType.SmallInt => integral && InRange(value, short.MinValue, short.MaxValue),
            ColumnType.Integer => integral && InRange(value, int.MinValue, int.MaxValue),
            ColumnType.BigInt => integral && InRange(value, long.MinValue, long.MaxValue),
            ColumnType.Real or ColumnType.Double => numeric,
            ColumnType.Decimal => integral || value is decimal,
            ColumnType.Boolean => value is bool,
            ColumnType.Text => value is string or char
                && (column.Length is null || value.ToString()!.Length <= column.Length),
            ColumnType.Binary => value is byte[],
            ColumnType.Guid => value is Guid,
            ColumnType.Date => PlatformScalarTypes.IsDateOnly(value.GetType()),
            ColumnType.Time => PlatformScalarTypes.IsTimeOnly(value.GetType()),
            ColumnType.Timestamp => value is DateTime,
            ColumnType.TimestampWithTimeZone => value is DateTimeOffset,
            ColumnType.Interval => value is TimeSpan,
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentException($"The default value is incompatible with column '{column.Name}'.");
        }
    }

    /// <summary>
    /// Checks whether an integral value fits within the specified bounds.
    /// </summary>
    /// <param name="value">The value value.</param>
    /// <param name="min">The min value.</param>
    /// <param name="max">The max value.</param>
    /// <returns>The operation result.</returns>
    private static bool InRange(object value, decimal min, decimal max)
    {
        var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        return number >= min && number <= max;
    }
}
