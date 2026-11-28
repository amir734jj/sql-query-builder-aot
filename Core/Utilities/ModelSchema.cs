// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using SqlQueryBuilderAot.Builders;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

/// <summary>Gets or sets the ModelSchema value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal static class ModelSchema<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    // Distinct runtime types can share an assembly-qualified name across load contexts.
    private static readonly string CacheKey = "SqlQueryBuilderAot.ModelSchema:" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Applies the cached or inferred model schema to a CREATE TABLE builder.
    /// </summary>
    /// <param name="builder">The builder value.</param>
    /// <param name="cache">The cache value.</param>
    internal static void Configure(StringCreateTableQueryBuilder builder, IMetadataCache cache)
    {
        var schema = cache.GetOrAdd(CacheKey, () => Infer(cache));
        builder.Table(schema.Table);
        foreach (var column in schema.Columns)
        {
            builder.Column(column.Name, column.Type, column.Nullable, column.Length, column.Precision, column.Scale);
            if (column.HasDefault)
            {
                builder.Default(column.Name, column.DefaultValue);
            }
        }

        if (schema.PrimaryKey.Length > 0)
        {
            builder.PrimaryKey(schema.PrimaryKey);
        }

        if (schema.GeneratedKey is not null)
        {
            builder.AutoIncrement(schema.GeneratedKey);
        }
    }

    /// <summary>
    /// Infers columns, defaults, and keys from model properties and attributes.
    /// </summary>
    /// <param name="cache">The cache value.</param>
    /// <returns>The operation result.</returns>
    private static InferredTableSchema Infer(IMetadataCache cache)
    {
        var table = ModelMetadata<T>.GetTableName(cache);
        var columns = new List<ColumnDefinition>();
        var keys = new List<string>();
        string? generatedKey = null;
        foreach (var property in typeof(T).GetProperties())
        {
            if (property.GetMethod is not { IsPublic: true, IsStatic: false }
                || property.GetIndexParameters().Length != 0 || property.IsDefined(typeof(NotMappedAttribute)))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(property.GetCustomAttribute<ColumnAttribute>()?.TypeName))
            {
                throw new NotSupportedException("Column TypeName is dialect-specific; use portable ColumnType values instead.");
            }

            var name = ModelMetadata<T>.GetColumnName(property);
            var underlying = Nullable.GetUnderlyingType(property.PropertyType);
            var type = underlying ?? property.PropertyType;
            var primaryKey = property.IsDefined(typeof(KeyAttribute));
            var nullable = !primaryKey && !property.IsDefined(typeof(RequiredAttribute))
                && (underlying is not null || !type.IsValueType);
            var length = property.GetCustomAttribute<MaxLengthAttribute>()?.Length
                ?? property.GetCustomAttribute<StringLengthAttribute>()?.MaximumLength;
            if (length == -1)
            {
                length = null;
            }

            var columnType = InferType(type);
            var column = new ColumnDefinition(
                name,
                columnType,
                nullable,
                length,
                type == typeof(ulong) ? 20 : null,
                type == typeof(ulong) ? 0 : null);
            ColumnDefinitionValidator.Validate(column);
            if (primaryKey)
            {
                keys.Add(name);
            }

            var generated = property.GetCustomAttribute<DatabaseGeneratedAttribute>()?.DatabaseGeneratedOption;
            if (generated == DatabaseGeneratedOption.Identity)
            {
                if (generatedKey is not null)
                {
                    throw new InvalidOperationException("Only one auto-increment column is supported.");
                }

                generatedKey = name;
            }
            else if (generated == DatabaseGeneratedOption.Computed)
            {
                throw new NotSupportedException("Computed columns are not supported.");
            }

            if (property.GetCustomAttribute<DefaultValueAttribute>() is { } defaultValue)
            {
                column = column with
                {
                    HasDefault = true,
                    DefaultValue = defaultValue.Value is byte[] bytes ? bytes.ToArray() : defaultValue.Value,
                };
            }

            columns.Add(column);
        }

        return new InferredTableSchema(table, columns.ToArray(), keys.ToArray(), generatedKey);
    }

    /// <summary>
    /// Maps a supported scalar model type to a portable column type.
    /// </summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
    private static ColumnType InferType(Type type)
    {
        if (type.IsEnum)
        {
            type = Enum.GetUnderlyingType(type);
        }

        if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short))
        {
            return ColumnType.SmallInt;
        }

        if (type == typeof(ushort) || type == typeof(int))
        {
            return ColumnType.Integer;
        }

        if (type == typeof(uint) || type == typeof(long))
        {
            return ColumnType.BigInt;
        }

        if (type == typeof(ulong) || type == typeof(decimal))
        {
            return ColumnType.Decimal;
        }

        if (PlatformScalarTypes.IsHalf(type) || type == typeof(float))
        {
            return ColumnType.Real;
        }

        if (type == typeof(double))
        {
            return ColumnType.Double;
        }

        if (type == typeof(bool))
        {
            return ColumnType.Boolean;
        }

        if (type == typeof(string) || type == typeof(char))
        {
            return ColumnType.Text;
        }

        if (type == typeof(byte[]))
        {
            return ColumnType.Binary;
        }

        if (type == typeof(Guid))
        {
            return ColumnType.Guid;
        }

        if (PlatformScalarTypes.IsDateOnly(type))
        {
            return ColumnType.Date;
        }

        if (PlatformScalarTypes.IsTimeOnly(type))
        {
            return ColumnType.Time;
        }

        if (type == typeof(DateTime))
        {
            return ColumnType.Timestamp;
        }

        if (type == typeof(DateTimeOffset))
        {
            return ColumnType.TimestampWithTimeZone;
        }

        if (type == typeof(TimeSpan))
        {
            return ColumnType.Interval;
        }

        throw new NotSupportedException($"Property type '{type.Name}' cannot be inferred as a SQL column. Use NotMapped for non-scalar properties.");
    }
}
