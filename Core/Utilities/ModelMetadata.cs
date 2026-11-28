using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

namespace SqlQueryBuilderAot.Utilities;

internal static class ModelMetadata<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Retrieves or creates the cached metadata for the model.
    /// </summary>
    private static CachedModelMetadata Get(IQueryCache cache)
    {
        return cache.GetOrAdd(typeof(ModelMetadata<T>),
            static () => new CachedModelMetadata(ReadTableName, ReadColumn));
    }

    /// <summary>
    /// Returns the model&apos;s mapped table name.
    /// </summary>
    internal static string GetTableName(IQueryCache cache)
    {
        return Get(cache).TableName;
    }

    /// <summary>
    /// Reads the table mapping or uses the model type name.
    /// </summary>
    private static string ReadTableName()
    {
        var table = typeof(T).GetCustomAttribute<TableAttribute>();
        if (!string.IsNullOrEmpty(table?.Schema))
        {
            throw new NotSupportedException("Table schemas are not supported by this builder.");
        }

        return table?.Name ?? typeof(T).Name;
    }

    /// <summary>
    /// Resolves a mapped column name from a model property.
    /// </summary>
    internal static string GetColumnName<TValue>(Expression<Func<T, TValue>> selector, IQueryCache cache)
    {
        var property = GetProperty(selector);
        return Get(cache).GetColumnName(property.Name);
    }

    /// <summary>
    /// Resolves a mapped column name from a model property.
    /// </summary>
    internal static string GetColumnName(Expression body, ParameterExpression parameter, IQueryCache cache)
    {
        return Get(cache).GetColumnName(GetProperty(body, parameter).Name);
    }

    /// <summary>
    /// Extracts a direct public instance property from a selector.
    /// </summary>
    internal static PropertyInfo GetProperty<TValue>(Expression<Func<T, TValue>> selector)
    {
        Guard.NotNull(selector);
        return GetProperty(selector.Body, selector.Parameters[0]);
    }

    /// <summary>
    /// Extracts a direct public instance property from a selector.
    /// </summary>
    private static PropertyInfo GetProperty(Expression body, ParameterExpression parameter)
    {
        if (body is UnaryExpression { NodeType: ExpressionType.Convert } conversion
            && conversion.Method is null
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
    /// Reads a model property&apos;s column mapping and exclusion metadata.
    /// </summary>
    private static ModelColumnMetadata ReadColumn(string name)
    {
        // Resolve through the annotated model type so trimming preserves attribute metadata.
        var property = typeof(T).GetProperty(name)
            ?? throw new ArgumentException("The property was not found on the model.", nameof(name));
        var notMapped = property.IsDefined(typeof(NotMappedAttribute));
        return new ModelColumnMetadata(notMapped ? property.Name : property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name,
            notMapped);
    }

    /// <summary>
    /// Resolves a mapped column name from a model property.
    /// </summary>
    internal static string GetColumnName(PropertyInfo property)
    {
        if (property.IsDefined(typeof(NotMappedAttribute)))
        {
            throw new ArgumentException("The selected property is marked NotMapped.", nameof(property));
        }

        return property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name;
    }
}
