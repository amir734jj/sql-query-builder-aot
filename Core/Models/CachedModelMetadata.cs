using System.Collections.Concurrent;

namespace SqlQueryBuilderAot.Models;

internal sealed record ModelColumnMetadata(string Name, bool NotMapped);

internal sealed class CachedModelMetadata(Func<string> tableFactory, Func<string, ModelColumnMetadata> columnFactory)
{
    private readonly Lazy<string> _tableName = new(tableFactory);
    private readonly ConcurrentDictionary<string, Lazy<ModelColumnMetadata>> _columns = new(StringComparer.Ordinal);

    internal string TableName => _tableName.Value;

    /// <summary>
    /// Returns the mapped column name for a model property.
    /// </summary>
    internal string GetColumnName(string propertyName)
    {
        var column = _columns.GetOrAdd(propertyName, static (name, factory) =>
            new Lazy<ModelColumnMetadata>(() => factory(name)), columnFactory).Value;
        if (column.NotMapped)
        {
            throw new ArgumentException("The selected property is marked NotMapped.", "property");
        }

        return column.Name;
    }
}
