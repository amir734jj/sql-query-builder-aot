using System.Globalization;

namespace SqlQueryBuilderAot;

public sealed class SqliteDialect : ISqlDialect
{
    public string AutoIncrementClause => "PRIMARY KEY AUTOINCREMENT";
    public bool AutoIncrementIncludesPrimaryKey => true;

    public string QuoteIdentifier(string identifier) => SqlIdentifier.Quote(identifier);

    public string GetParameterName(int index)
    {
        Guard.NotNegative(index);
        return "@p" + index.ToString(CultureInfo.InvariantCulture);
    }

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
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown column type.")
        };
        return SqlTypeName.WithPrecision(keyword, precision, scale);
    }

    public string FormatLiteral(object? value) => SqlLiteral.Format(value);
}
