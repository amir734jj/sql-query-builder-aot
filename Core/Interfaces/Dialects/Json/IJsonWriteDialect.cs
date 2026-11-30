// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects.Json;

using System.Text;
using SqlQueryBuilderAot.Interfaces.Dialects;

/// <summary>Provides parameterized JSON document and path-update SQL.</summary>
public interface IJsonWriteDialect : ISqlDialect
{
    /// <summary>Appends a JSON conversion around a parameter, preserving its recorded SQL offset.</summary>
    /// <param name="sql">The SQL output.</param>
    /// <param name="appendParameter">Appends the parameter exactly once to the same output.</param>
    void AppendJsonValue(StringBuilder sql, Action appendParameter);

    /// <summary>Appends a native JSON path update; an empty root path replaces the document.</summary>
    /// <param name="sql">The SQL output.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="appendSource">Appends the source document to the same output.</param>
    /// <param name="appendValue">Appends the JSON value to the same output.</param>
    void AppendJsonSet(StringBuilder sql, string path, Action appendSource, Action appendValue);
}
