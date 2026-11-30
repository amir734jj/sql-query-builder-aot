// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Output;

using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Rendering.Diagnostics;

/// <summary>Gets or sets the BuiltQuery value.</summary>
/// <param name="Sql">The sql value.</param>
/// <param name="QueryParameters">The query parameters value.</param>
internal sealed record BuiltQuery(string Sql, IReadOnlyList<QueryParameter> QueryParameters) : IBuiltQuery
{
    /// <summary>Gets the Parameters value.</summary>
    public IReadOnlyList<IQueryParameter> Parameters => this.QueryParameters;

    /// <summary>
    /// Returns the unformatted SQL with parameter placeholders.
    /// </summary>
    /// <returns>The operation result.</returns>
    public override string ToString()
    {
        return this.ToString(formatted: false);
    }

    /// <summary>
    /// Returns a SQL preview, optionally substituting values for diagnostics only.
    /// </summary>
    /// <param name="formatted">Whether to indent the preview as multiline SQL.</param>
    /// <param name="inlineParameters">Whether to substitute parameter values; do not execute substituted previews.</param>
    /// <returns>The SQL preview.</returns>
    public string ToString(bool formatted = false, bool inlineParameters = false)
    {
        return SqlDebugView.Format(this.Sql, this.QueryParameters, formatted, inlineParameters);
    }
}
