namespace SqlQueryBuilderAot.Interfaces;

public interface IQueryParameter
{
    string Name { get; }
    object Value { get; }
}
