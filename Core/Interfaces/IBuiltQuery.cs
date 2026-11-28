namespace SqlQueryBuilderAot;

public interface IBuiltQuery
{
    string Sql { get; }
    IReadOnlyList<IQueryParameter> Parameters { get; }
}
