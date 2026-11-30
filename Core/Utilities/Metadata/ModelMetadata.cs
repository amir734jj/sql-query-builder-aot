// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Metadata;

using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Models.Metadata;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the ModelMetadata value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal static class ModelMetadata<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    // Distinct runtime types can share an assembly-qualified name across load contexts.
    private static readonly string CacheKey = "SqlQueryBuilderAot.ModelMetadata:" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Returns the model's mapped table name.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="cache">The cache value.</param>
    internal static TableName GetTableName(IMetadataCache cache)
    {
        return Get(cache).TableName;
    }

    /// <summary>
    /// Resolves a mapped column name from a model property.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="selector">The selector value.</param>
    /// <param name="cache">The cache value.</param>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    internal static string GetColumnName<TValue>(Expression<Func<T, TValue>> selector, IMetadataCache cache)
    {
        var property = GetProperty(selector);
        return Get(cache).GetColumnName(property.Name);
    }

    /// <summary>
    /// Resolves a mapped column name from a model property.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="body">The body value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <param name="cache">The cache value.</param>
    internal static string GetColumnName(Expression body, ParameterExpression parameter, IMetadataCache cache)
    {
        return Get(cache).GetColumnName(GetProperty(body, parameter).Name);
    }

    /// <summary>
    /// Extracts a direct public instance property from a selector.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="selector">The selector value.</param>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    internal static PropertyInfo GetProperty<TValue>(Expression<Func<T, TValue>> selector)
    {
        Guard.NotNull(selector);
        return GetProperty(selector.Body, selector.Parameters[0]);
    }

    /// <summary>
    /// Resolves a mapped column name from a model property.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="property">The property value.</param>
    internal static string GetColumnName(PropertyInfo property)
    {
        if (property.IsDefined(typeof(NotMappedAttribute)))
        {
            throw new ArgumentException("The selected property is marked NotMapped.", nameof(property));
        }

        return property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name;
    }

    /// <summary>
    /// Retrieves or creates the cached metadata for the model.
    /// </summary>
    /// <param name="cache">The cache value.</param>
    /// <returns>The operation result.</returns>
    private static CachedModelMetadata Get(IMetadataCache cache)
    {
        return cache.GetOrAdd(
            CacheKey,
            static () => new CachedModelMetadata(ReadTableName, ReadColumn));
    }

    /// <summary>
    /// Reads the table mapping or uses the model type name.
    /// </summary>
    /// <returns>The operation result.</returns>
    private static TableName ReadTableName()
    {
        var table = typeof(T).GetCustomAttribute<TableAttribute>();
        return new TableName(table?.Name ?? typeof(T).Name, string.IsNullOrEmpty(table?.Schema) ? null : table.Schema);
    }

    /// <summary>
    /// Extracts a direct public instance property from a selector.
    /// </summary>
    /// <param name="body">The body value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <returns>The operation result.</returns>
    private static PropertyInfo GetProperty(Expression body, ParameterExpression parameter)
    {
        if (body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            && (conversion.Type == typeof(object)
                || Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type))
        {
            body = conversion.Operand;
        }

        if (body is not MemberExpression { Member: PropertyInfo selected } member
            || member.Expression != parameter
            || selected.GetMethod is not { IsPublic: true, IsStatic: false }
            || selected.GetIndexParameters().Length != 0)
        {
            throw new ArgumentException("Select a direct public instance property of the model.", nameof(body));
        }

        return selected;
    }

    /// <summary>
    /// Reads a model property's column mapping and exclusion metadata.
    /// </summary>
    /// <param name="name">The name value.</param>
    /// <returns>The operation result.</returns>
    private static ModelColumnMetadata ReadColumn(string name)
    {
        // Resolve through the annotated model type so trimming preserves attribute metadata.
        var property = typeof(T).GetProperty(name)
            ?? throw new ArgumentException("The property was not found on the model.", nameof(name));
        var notMapped = property.IsDefined(typeof(NotMappedAttribute));
        return new ModelColumnMetadata(
            notMapped ? property.Name : property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name,
            notMapped);
    }
}
