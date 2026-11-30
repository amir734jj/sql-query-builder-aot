// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects;

using SqlQueryBuilderAot.Enums;

/// <summary>
/// Defines database-specific SQL syntax and literal formatting.
/// </summary>
public interface ISqlDialect
{
    /// <summary>
    /// Gets the generated-key clause, for example <c>AUTO_INCREMENT</c>.
    /// </summary>
    string AutoIncrementClause { get; }

    /// <summary>
    /// Gets a value indicating whether the generated-key clause already declares a primary key.
    /// </summary>
    bool AutoIncrementIncludesPrimaryKey { get; }

    /// <summary>
    /// Quotes an identifier, for example <c>"Users"</c> or <c>`Users`</c>.
    /// </summary>
    /// <param name="identifier">The identifier to quote.</param>
    /// <returns>The quoted SQL identifier.</returns>
    string QuoteIdentifier(string identifier);

    /// <summary>
    /// Returns the parameter name for a zero-based index, including its marker, for example <c>@p0</c>.
    /// </summary>
    /// <param name="index">The zero-based parameter index.</param>
    /// <returns>The parameter name, including its SQL marker.</returns>
    string GetParameterName(int index);

    /// <summary>
    /// Returns the SQL type declaration for a column, for example <c>VARCHAR(100)</c>.
    /// </summary>
    /// <param name="type">The portable column type.</param>
    /// <param name="length">The optional maximum length.</param>
    /// <param name="precision">The optional numeric precision.</param>
    /// <param name="scale">The optional numeric scale.</param>
    /// <returns>The SQL type declaration.</returns>
    string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null);

    /// <summary>
    /// Formats a value as an SQL literal, for example <c>42</c>; query values are normally parameterized instead.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <returns>The SQL literal.</returns>
    string FormatLiteral(object? value);
}
