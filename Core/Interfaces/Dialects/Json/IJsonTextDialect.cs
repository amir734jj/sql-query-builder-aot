// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects.Json;

using SqlQueryBuilderAot.Interfaces.Dialects;

/// <summary>Provides SQL for extracting a JSON value as text.</summary>
public interface IJsonTextDialect : ISqlDialect
{
    /// <summary>Formats JSON text extraction, returning SQL NULL for missing values and JSON null.</summary>
    /// <param name="columnExpression">The already quoted and optionally qualified column expression.</param>
    /// <param name="path">A portable JSON path using property names and non-negative array indexes.</param>
    /// <returns>The SQL expression without an output alias.</returns>
    string FormatJsonText(string columnExpression, string path);
}
