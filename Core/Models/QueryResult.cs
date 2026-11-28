using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;

namespace SqlQueryBuilderAot.Models;

internal sealed record BuiltQuery(string Sql, IReadOnlyList<QueryParameter> QueryParameters) : IBuiltQuery
{
    public IReadOnlyList<IQueryParameter> Parameters
    {
        get { return QueryParameters; }
    }

    public override string ToString()
    {
        return SqlDebugView.Format(Sql, QueryParameters);
    }
}

internal sealed record QueryParameter(string Name, object Value, int SqlOffset) : IQueryParameter;
