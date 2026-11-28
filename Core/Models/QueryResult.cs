namespace SqlQueryBuilderAot;

internal sealed record BuiltQuery(string Sql, IReadOnlyList<QueryParameter> QueryParameters) : IBuiltQuery
{
    public IReadOnlyList<IQueryParameter> Parameters => QueryParameters;

    public override string ToString() => SqlDebugView.Format(Sql, QueryParameters);
}

internal sealed record QueryParameter(string Name, object Value, int SqlOffset) : IQueryParameter;
