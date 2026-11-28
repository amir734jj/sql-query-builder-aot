namespace SqlQueryBuilderAot.Interfaces;

public interface IBuiltQuery
{
    string Sql { get; }
    IReadOnlyList<IQueryParameter> Parameters { get; }
}
