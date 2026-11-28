// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;

/// <summary>Gets or sets the BuiltQuery value.</summary>
/// <param name="Sql">The sql value.</param>
/// <param name="QueryParameters">The query parameters value.</param>
internal sealed record BuiltQuery(string Sql, IReadOnlyList<QueryParameter> QueryParameters) : IBuiltQuery
{
    /// <summary>Gets the Parameters value.</summary>
    public IReadOnlyList<IQueryParameter> Parameters => this.QueryParameters;

    /// <summary>
    /// Returns a diagnostic SQL preview with formatted values; do not execute this preview.
    /// </summary>
    /// <returns>The operation result.</returns>
    public override string ToString()
    {
        return SqlDebugView.Format(this.Sql, this.QueryParameters);
    }
}
