using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface ISqlDialect
{
    string QuoteIdentifier(string identifier);
    string GetParameterName(int index);
    string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null);
    string FormatLiteral(object? value);
    string AutoIncrementClause { get; }
    // Avoid a duplicate table-level primary key when the generated-key clause declares it.
    bool AutoIncrementIncludesPrimaryKey { get; }
}
