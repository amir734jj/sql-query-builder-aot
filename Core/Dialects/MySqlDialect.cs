// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>
/// SQL syntax for MySQL 8.0.13 and later.
/// </summary>
public sealed class MySqlDialect : IJoinTypeDialect
{
    /// <summary>Gets the AutoIncrementClause value.</summary>
    public string AutoIncrementClause => "AUTO_INCREMENT";

    /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
    public bool AutoIncrementIncludesPrimaryKey => false;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier)
    {
        Guard.NotNullOrWhiteSpace(identifier);
        if (identifier.Contains('\0'))
        {
            throw new ArgumentException("MySQL identifiers cannot contain NUL.", nameof(identifier));
        }

        return $"`{identifier.Replace("`", "``")}`";
    }

    /// <inheritdoc />
    public string GetParameterName(int index)
    {
        Guard.NotNegative(index);
        return "@p" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public bool SupportsJoin(JoinType joinType)
    {
        return joinType switch
        {
            JoinType.Inner or JoinType.Left or JoinType.Right or JoinType.Cross => true,
            JoinType.Full => false,
            _ => throw new ArgumentOutOfRangeException(nameof(joinType), joinType, "Unknown join type."),
        };
    }

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        ColumnDefinitionValidator.ValidateType(type, length, precision, scale);
        if (precision > 65)
        {
            throw new ArgumentOutOfRangeException(nameof(precision), "MySQL supports decimal precision up to 65.");
        }

        if (scale > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "MySQL supports decimal scale up to 30.");
        }

        if (length > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "MySQL VARCHAR length cannot exceed 65535.");
        }

        return type switch
        {
            ColumnType.SmallInt => "SMALLINT",
            ColumnType.Integer => "INTEGER",
            ColumnType.BigInt => "BIGINT",
            ColumnType.Real => "FLOAT",
            ColumnType.Double => "DOUBLE",
            ColumnType.Decimal => precision is null ? "DECIMAL(65, 30)" : SqlTypeName.WithPrecision("DECIMAL", precision, scale),
            ColumnType.Boolean => "BOOLEAN",
            ColumnType.Text => length is null ? "TEXT" : $"VARCHAR({length.Value.ToString(CultureInfo.InvariantCulture)})",
            ColumnType.Binary => "BLOB",
            ColumnType.Guid => "CHAR(36)",
            ColumnType.Date => "DATE",
            ColumnType.Time => "TIME(6)",
            ColumnType.Timestamp => "DATETIME(6)",
            ColumnType.TimestampWithTimeZone or ColumnType.Interval =>
                throw new NotSupportedException($"MySQL does not support column type {type}."),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown column type."),
        };
    }

    /// <inheritdoc />
    public string FormatLiteral(object? value)
    {
        return value switch
        {
            string text => TextLiteral(text),
            char character => TextLiteral(character.ToString()),
            DateTime { Year: >= 1000 } date when date.Ticks % 10 == 0 =>
                SqlLiteral.Quote(date.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)),
            DateTime { Year: < 1000 } =>
                throw new NotSupportedException("MySQL DATETIME defaults must be in the range 1000-9999."),
            DateTime => throw new NotSupportedException("MySQL supports at most six fractional digits for date/time defaults."),
            IFormattable date when PlatformScalarTypes.IsDateOnly(value.GetType()) => FormatDate(date),
            IFormattable time when PlatformScalarTypes.IsTimeOnly(value.GetType()) => FormatTime(time),
            DateTimeOffset or TimeSpan => throw new NotSupportedException("MySQL has no equivalent timezone-aware timestamp or interval type."),
            _ => SqlLiteral.Format(value),
        };
    }

    /// <summary>
    /// Rejects TEXT and BLOB keys that would require unsupported index prefixes.
    /// </summary>
    /// <param name="table">The table value.</param>
    internal static void ValidateTable(CreateTableQueryState table)
    {
        foreach (var column in table.Columns)
        {
            if ((column.Type == ColumnType.Binary || column is { Type: ColumnType.Text, Length: null })
                && (table.PrimaryKey.Contains(column.Name)
                    || table.UniqueConstraints.Any(columns => columns.Contains(column.Name))
                    || table.ForeignKeys.Any(key => key.Columns.Contains(column.Name))))
            {
                throw new NotSupportedException("MySQL keys on TEXT or BLOB require an index prefix, which this builder does not support.");
            }
        }
    }

    /// <summary>
    /// Encodes text as a UTF-8 conversion expression independent of SQL escape modes.
    /// </summary>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    private static string TextLiteral(string value)
    {
        var bytes = new UTF8Encoding(false, true).GetBytes(value);
        return $"CONVERT(X'{HexEncoding.Encode(bytes)}' USING utf8mb4)";
    }

    /// <summary>
    /// Formats a MySQL time default after validating its precision.
    /// </summary>
    /// <param name="time">The time value.</param>
    /// <returns>The operation result.</returns>
    private static string FormatTime(IFormattable time)
    {
        var value = time.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
        if (value[value.Length - 1] != '0')
        {
            throw new NotSupportedException("MySQL supports at most six fractional digits for date/time defaults.");
        }

        return SqlLiteral.Quote(value.Substring(0, value.Length - 1));
    }

    /// <summary>
    /// Formats a MySQL date default after validating its supported range.
    /// </summary>
    /// <param name="date">The date value.</param>
    /// <returns>The operation result.</returns>
    private static string FormatDate(IFormattable date)
    {
        var value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (string.CompareOrdinal(value, "1000-01-01") < 0)
        {
            throw new NotSupportedException("MySQL DATE defaults must be in the range 1000-9999.");
        }

        return SqlLiteral.Quote(value);
    }
}
