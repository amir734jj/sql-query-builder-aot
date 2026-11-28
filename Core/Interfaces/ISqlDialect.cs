using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Defines database-specific SQL syntax and literal formatting.
/// </summary>
public interface ISqlDialect
{
    /// <summary>
    /// Quotes an identifier, for example <c>"Users"</c> or <c>`Users`</c>.
    /// </summary>
    string QuoteIdentifier(string identifier);
    /// <summary>
    /// Returns the parameter name for a zero-based index, including its marker, for example <c>@p0</c>.
    /// </summary>
    string GetParameterName(int index);
    /// <summary>
    /// Returns the SQL type declaration for a column, for example <c>VARCHAR(100)</c>.
    /// </summary>
    string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null);
    /// <summary>
    /// Formats a value as an SQL literal, for example <c>42</c>; query values are normally parameterized instead.
    /// </summary>
    string FormatLiteral(object? value);
    /// <summary>
    /// Gets the generated-key clause, for example <c>AUTO_INCREMENT</c>.
    /// </summary>
    string AutoIncrementClause { get; }
    /// <summary>
    /// Gets whether the generated-key clause already declares a primary key.
    /// </summary>
    bool AutoIncrementIncludesPrimaryKey { get; }
}
