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
    private static CachedModelMetadata Get(IQueryCache cache)
    {
        return cache.GetOrAdd(typeof(ModelMetadata<T>),
            static () => new CachedModelMetadata(ReadTableName, ReadColumn));
    }

    internal static string GetTableName(IQueryCache cache)
    {
        return Get(cache).TableName;
    }

    private static string ReadTableName()
    {
        var table = typeof(T).GetCustomAttribute<TableAttribute>();
        if (!string.IsNullOrEmpty(table?.Schema))
        {
            throw new NotSupportedException("Table schemas are not supported by this builder.");
        }

        return table?.Name ?? typeof(T).Name;
    }

    internal static string GetColumnName<TValue>(Expression<Func<T, TValue>> selector, IQueryCache cache)
    {
        Guard.NotNull(selector);
        return GetColumnName(selector.Body, selector.Parameters[0], cache);
    }

    internal static string GetColumnName(Expression body, ParameterExpression parameter, IQueryCache cache)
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

        return Get(cache).GetColumnName(selected.Name);
    }

    private static ModelColumnMetadata ReadColumn(string name)
    {
        // Resolve through the annotated model type so trimming preserves attribute metadata.
        var property = typeof(T).GetProperty(name)
            ?? throw new ArgumentException("The property was not found on the model.", nameof(name));
        var notMapped = property.IsDefined(typeof(NotMappedAttribute));
        return new ModelColumnMetadata(notMapped ? property.Name : property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name,
            notMapped);
    }

    internal static string GetColumnName(PropertyInfo property)
    {
        if (property.IsDefined(typeof(NotMappedAttribute)))
        {
            throw new ArgumentException("The selected property is marked NotMapped.", nameof(property));
        }

        return property.GetCustomAttribute<ColumnAttribute>()?.Name ?? property.Name;
    }
}
