// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Metadata;

using System.Collections.Concurrent;
using SqlQueryBuilderAot.Models.Schema;

/// <summary>Gets or sets the CachedModelMetadata value.</summary>
/// <param name="tableFactory">The factory used to read the table name.</param>
/// <param name="columnFactory">The factory used to read mapped column metadata.</param>
internal sealed class CachedModelMetadata(Func<TableName> tableFactory, Func<string, ModelColumnMetadata> columnFactory)
{
    private readonly Lazy<TableName> tableName = new(tableFactory);

    private readonly ConcurrentDictionary<string, Lazy<ModelColumnMetadata>> columns = new(StringComparer.Ordinal);

    /// <summary>Gets the TableName value.</summary>
    internal TableName TableName => this.tableName.Value;

    /// <summary>
    /// Returns the mapped column name for a model property.
    /// </summary>
    /// <param name="propertyName">The property name value.</param>
    /// <returns>The operation result.</returns>
    internal string GetColumnName(string propertyName)
    {
        var column = this.columns.GetOrAdd(
            propertyName,
            static (name, factory) =>
                new Lazy<ModelColumnMetadata>(() => factory(name)),
            columnFactory).Value;
        if (column.NotMapped)
        {
            throw new ArgumentException("The selected property is marked NotMapped.", "property");
        }

        return column.Name;
    }
}
