using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;

namespace SqlQueryBuilderAot.Models;

internal sealed record BuiltQuery(string Sql, IReadOnlyList<QueryParameter> QueryParameters) : IBuiltQuery
{
    public IReadOnlyList<IQueryParameter> Parameters => QueryParameters;

    /// <summary>
    /// Returns a diagnostic SQL preview with formatted values; do not execute this preview.
    /// </summary>
    public override string ToString()
    {
        return SqlDebugView.Format(Sql, QueryParameters);
    }
}

internal sealed record QueryParameter(string Name, object Value, int SqlOffset) : IQueryParameter;
