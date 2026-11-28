namespace SqlQueryBuilderAot;

public interface IQueryParameter
{
    string Name { get; }
    object Value { get; }
}
