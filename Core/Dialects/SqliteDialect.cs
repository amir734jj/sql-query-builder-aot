// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.Utilities;

/// <summary>Gets or sets the SqliteDialect value.</summary>
public sealed class SqliteDialect : IInsertReturningDialect, IUpdateReturningDialect, IDeleteReturningDialect, IJsonTextDialect, IJsonWriteDialect
{
    /// <summary>Gets the AutoIncrementClause value.</summary>
    public string AutoIncrementClause => "PRIMARY KEY AUTOINCREMENT";

    /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
    public bool AutoIncrementIncludesPrimaryKey => true;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier)
    {
        return SqlIdentifier.Quote(identifier);
    }

    /// <inheritdoc />
    public string GetParameterName(int index)
    {
        Guard.NotNegative(index);
        return "@p" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        ColumnDefinitionValidator.ValidateType(type, length, precision, scale);
        var keyword = type switch
        {
            ColumnType.SmallInt or ColumnType.Integer or ColumnType.BigInt or ColumnType.Boolean => "INTEGER",
            ColumnType.Real or ColumnType.Double => "REAL",
            ColumnType.Decimal => "NUMERIC",
            ColumnType.Binary => "BLOB",
            ColumnType.Text or ColumnType.Guid or ColumnType.Date or ColumnType.Time
                or ColumnType.Timestamp or ColumnType.TimestampWithTimeZone or ColumnType.Interval => "TEXT",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown column type."),
        };
        return SqlTypeName.WithPrecision(keyword, precision, scale);
    }

    /// <inheritdoc />
    public string FormatLiteral(object? value)
    {
        return SqlLiteral.Format(value);
    }

    /// <inheritdoc />
    public string FormatJsonText(string columnExpression, string path)
    {
        Guard.NotNullOrWhiteSpace(columnExpression);
        JsonPath.Parse(path);
        var literal = SqlLiteral.Quote(path);
        return $"CASE json_type({columnExpression}, {literal}) WHEN 'true' THEN 'true' WHEN 'false' THEN 'false' "
            + $"ELSE CAST(json_extract({columnExpression}, {literal}) AS TEXT) END";
    }

    /// <inheritdoc />
    public void AppendJsonValue(StringBuilder sql, Action appendParameter)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendParameter);
        sql.Append("json(");
        appendParameter();
        sql.Append(')');
    }

    /// <inheritdoc />
    public void AppendJsonSet(StringBuilder sql, string path, Action appendSource, Action appendValue)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendSource);
        Guard.NotNull(appendValue);
        JsonPath.Parse(path);
        sql.Append("json_set(");
        appendSource();
        sql.Append(", ").Append(SqlLiteral.Quote(path)).Append(", ");
        appendValue();
        sql.Append(')');
    }
}
