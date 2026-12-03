// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Rendering.Literals;
using SqlQueryBuilderAot.States.Schema;
using SqlQueryBuilderAot.Utilities.Formatting;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>
/// SQL syntax for MySQL 8.0.13 and later.
/// </summary>
public sealed class MySqlDialect : IJoinTypeDialect, IJsonTextDialect, IJsonWriteDialect, IArithmeticProjectionDialect, IDialectCapabilities
{
    /// <inheritdoc />
    public string CacheKey => "mysql";

    /// <inheritdoc />
    public string DisplayName => "MySQL";

    /// <inheritdoc />
    public IEqualityComparer<string?> IdentifierComparer => StringComparer.OrdinalIgnoreCase;

    /// <inheritdoc />
    public InsertConflictSyntax InsertConflictSyntax => BuiltInDialectCapabilities.MySql.SupportsOnDuplicateKeyUpdate
        ? InsertConflictSyntax.OnDuplicateKey
        : InsertConflictSyntax.None;

    /// <inheritdoc />
    public bool UpsertUsesValuesReference => true;

    /// <inheritdoc />
    public bool SupportsLimitedInSubquery => BuiltInDialectCapabilities.MySql.SupportsLimitedInSubquery;

    /// <inheritdoc />
    public bool SupportsDistinctOrderByUnselectedColumns => BuiltInDialectCapabilities.MySql.SupportsDistinctOrderByUnselectedColumns;

    /// <inheritdoc />
    public bool SupportsCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsRecursiveCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsUnion => true;

    /// <inheritdoc />
    public bool SupportsAlterTable => true;

    /// <inheritdoc />
    public bool SupportsPartialColumnChanges => BuiltInDialectCapabilities.MySql.SupportsPartialColumnChanges;

    /// <inheritdoc />
    public DropConstraintSyntax DropConstraintSyntax => DropConstraintSyntax.MySql;

    /// <inheritdoc />
    public bool RejectsUnprefixedTextKeys => BuiltInDialectCapabilities.MySql.RejectsUnprefixedTextKeys;

    /// <inheritdoc />
    public bool SupportsCreateIndex => true;

    /// <inheritdoc />
    public bool SupportsCreateIndexIfNotExists => BuiltInDialectCapabilities.MySql.SupportsCreateIndexIfNotExists;

    /// <inheritdoc />
    public bool SupportsPartialIndexes => BuiltInDialectCapabilities.MySql.SupportsPartialIndexes;

    /// <inheritdoc />
    public bool SupportsDropTable => true;

    /// <inheritdoc />
    public bool SupportsDropIndex => true;

    /// <inheritdoc />
    public bool DropIndexRequiresTable => BuiltInDialectCapabilities.MySql.DropIndexRequiresTable;

    /// <inheritdoc />
    public bool SupportsDropIndexIfNotExists => BuiltInDialectCapabilities.MySql.SupportsDropIndexIfNotExists;

    /// <inheritdoc />
    public bool SupportsDateTimeOffsetArithmetic => BuiltInDialectCapabilities.MySql.SupportsDateTimeOffsetArithmetic;

    /// <inheritdoc />
    public bool RequiresFullTableRebuildForAlterations => BuiltInDialectCapabilities.MySql.RequiresFullTableRebuildForAlterations;

    /// <inheritdoc />
    public bool SupportsQualifiedForeignKeyReferences => BuiltInDialectCapabilities.MySql.SupportsQualifiedForeignKeyReferences;

    /// <inheritdoc />
    public bool SupportsAddNotNullWithoutDefault => BuiltInDialectCapabilities.MySql.SupportsAddNotNullWithoutDefault;

    /// <inheritdoc />
    public bool ValidatesUniqueTextKeys => BuiltInDialectCapabilities.MySql.ValidatesUniqueTextKeys;

    /// <summary>Gets the AutoIncrementClause value.</summary>
    public string AutoIncrementClause => "AUTO_INCREMENT";

    /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
    public bool AutoIncrementIncludesPrimaryKey => false;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier)
    {
        return QuoteIdentifierCore(identifier, "MySQL", BuiltInDialectCapabilities.MySql);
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
            JoinType.Full => BuiltInDialectCapabilities.MySql.SupportsFullJoin,
            _ => throw new ArgumentOutOfRangeException(nameof(joinType), joinType, "Unknown join type."),
        };
    }

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        return GetColumnTypeCore(type, length, precision, scale, "MySQL", BuiltInDialectCapabilities.MySql);
    }

    /// <inheritdoc />
    public string FormatLiteral(object? value)
    {
        return FormatLiteralCore(value, "MySQL");
    }

    /// <inheritdoc />
    public string GetArithmeticCastType(ColumnType type)
    {
        return "SIGNED";
    }

    /// <inheritdoc />
    public void AppendArithmeticFunction(StringBuilder sql, string function, IReadOnlyList<Action> appendArguments)
    {
        ArithmeticFunctionRenderer.Append(sql, function, appendArguments, ArithmeticFunctionFamily.MySql);
    }

    /// <inheritdoc />
    public string FormatJsonText(string columnExpression, string path)
    {
        Guard.NotNullOrWhiteSpace(columnExpression);
        JsonPath.Parse(path);
        var extracted = $"JSON_EXTRACT({columnExpression}, {SqlLiteral.Quote(path)})";
        return $"CASE JSON_TYPE({extracted}) WHEN 'NULL' THEN NULL ELSE JSON_UNQUOTE({extracted}) END";
    }

    /// <inheritdoc />
    public void AppendJsonValue(StringBuilder sql, Action appendParameter)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendParameter);
        sql.Append("CAST(");
        appendParameter();
        sql.Append(" AS JSON)");
    }

    /// <inheritdoc />
    public void AppendJsonSet(StringBuilder sql, string path, Action appendSource, Action appendValue)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendSource);
        Guard.NotNull(appendValue);
        JsonPath.Parse(path);
        sql.Append("JSON_SET(");
        appendSource();
        sql.Append(", ").Append(SqlLiteral.Quote(path)).Append(", ");
        appendValue();
        sql.Append(')');
    }

    /// <inheritdoc />
    public bool SupportsArithmeticBinaryOperator(string operatorText)
    {
        return operatorText is "+" or "-" or "*" or "/" or "%" or "DIV";
    }

    /// <inheritdoc />
    public string GetArithmeticBinaryOperator(string operatorText)
    {
        return operatorText;
    }

    /// <inheritdoc />
    public bool SupportsArithmeticUnaryOperator(string operatorText)
    {
        return operatorText is "-";
    }

    /// <summary>Quotes an identifier using shared MySQL-family syntax.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="database">The database name used in validation errors.</param>
    /// <param name="capabilities">The shared identifier restrictions.</param>
    /// <returns>The escaped identifier.</returns>
    internal static string QuoteIdentifierCore(string identifier, string database, BuiltInDialectCapabilities capabilities)
    {
        Guard.NotNullOrWhiteSpace(identifier);
        if (capabilities.RejectsNulIdentifiers && identifier.Contains('\0'))
        {
            throw new ArgumentException($"{database} identifiers cannot contain NUL.", nameof(identifier));
        }

        return $"`{identifier.Replace("`", "``")}`";
    }

    /// <summary>Maps shared column syntax while checking database-specific decimal limits.</summary>
    /// <param name="type">The portable type.</param>
    /// <param name="length">The text length.</param>
    /// <param name="precision">The decimal precision.</param>
    /// <param name="scale">The decimal scale.</param>
    /// <param name="database">The database name.</param>
    /// <param name="capabilities">The shared column limits.</param>
    /// <returns>The SQL type.</returns>
    internal static string GetColumnTypeCore(ColumnType type, int? length, int? precision, int? scale, string database, BuiltInDialectCapabilities capabilities)
    {
        ColumnDefinitionValidator.ValidateType(type, length, precision, scale);
        if (precision > capabilities.MaximumDecimalPrecision)
        {
            throw new ArgumentOutOfRangeException(nameof(precision), $"{database} supports decimal precision up to {capabilities.MaximumDecimalPrecision}.");
        }

        if (scale > capabilities.MaximumDecimalScale)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), $"{database} supports decimal scale up to {capabilities.MaximumDecimalScale}.");
        }

        if (length > capabilities.MaximumTextLength)
        {
            throw new ArgumentOutOfRangeException(nameof(length), $"{database} VARCHAR length cannot exceed {capabilities.MaximumTextLength}.");
        }

        if (!capabilities.SupportsTimeZoneColumnTypes && type is ColumnType.TimestampWithTimeZone or ColumnType.Interval)
        {
            throw new NotSupportedException($"{database} does not support column type {type}.");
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
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown column type."),
        };
    }

    /// <summary>Formats a literal using shared MySQL-family syntax.</summary>
    /// <param name="value">The literal value.</param>
    /// <param name="database">The database name.</param>
    /// <returns>The escaped SQL literal.</returns>
    internal static string FormatLiteralCore(object? value, string database)
    {
        return value switch
        {
            string text => TextLiteral(text),
            char character => TextLiteral(character.ToString()),
            DateTime { Year: >= 1000 } date when date.Ticks % 10 == 0 =>
                SqlLiteral.Quote(date.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)),
            DateTime { Year: < 1000 } =>
                throw new NotSupportedException($"{database} DATETIME defaults must be in the range 1000-9999."),
            DateTime => throw new NotSupportedException($"{database} supports at most six fractional digits for date/time defaults."),
            IFormattable date when PlatformScalarTypes.IsDateOnly(value.GetType()) => FormatDate(date, database),
            IFormattable time when PlatformScalarTypes.IsTimeOnly(value.GetType()) => FormatTime(time, database),
            DateTimeOffset or TimeSpan => throw new NotSupportedException($"{database} has no equivalent timezone-aware timestamp or interval type."),
            _ => SqlLiteral.Format(value),
        };
    }

    /// <summary>
    /// Rejects TEXT and BLOB keys that would require unsupported index prefixes.
    /// </summary>
    /// <param name="table">The table value.</param>
    /// <param name="database">The database name.</param>
    /// <param name="validateUniqueKeys">Whether unique keys also require index prefixes.</param>
    internal static void ValidateTable(CreateTableQueryState table, string database = "MySQL", bool validateUniqueKeys = true)
    {
        foreach (var column in table.Columns)
        {
            if ((column.Type == ColumnType.Binary || column is { Type: ColumnType.Text, Length: null })
                && (table.PrimaryKey.Contains(column.Name)
                    || (validateUniqueKeys && table.UniqueConstraints.Any(columns => columns.Contains(column.Name)))
                    || table.ForeignKeys.Any(key => key.Columns.Contains(column.Name))))
            {
                throw new NotSupportedException($"{database} keys on TEXT or BLOB require an index prefix, which this builder does not support.");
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
    /// <param name="database">The database name.</param>
    /// <returns>The operation result.</returns>
    private static string FormatTime(IFormattable time, string database)
    {
        var value = time.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
        if (value[value.Length - 1] != '0')
        {
            throw new NotSupportedException($"{database} supports at most six fractional digits for date/time defaults.");
        }

        return SqlLiteral.Quote(value.Substring(0, value.Length - 1));
    }

    /// <summary>
    /// Formats a MySQL date default after validating its supported range.
    /// </summary>
    /// <param name="date">The date value.</param>
    /// <param name="database">The database name.</param>
    /// <returns>The operation result.</returns>
    private static string FormatDate(IFormattable date, string database)
    {
        var value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (string.CompareOrdinal(value, "1000-01-01") < 0)
        {
            throw new NotSupportedException($"{database} DATE defaults must be in the range 1000-9999.");
        }

        return SqlLiteral.Quote(value);
    }
}
