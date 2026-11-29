// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>Gets or sets the TypedCreateTableQueryBuilder value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class TypedCreateTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : ICreateTableQueryBuilder<T>
{
    private readonly QueryBuilderContext context;

    private readonly StringCreateTableQueryBuilder builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedCreateTableQueryBuilder{T}"/> class.
    /// Initializes a CREATE TABLE builder from the mapped model schema.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal TypedCreateTableQueryBuilder(QueryBuilderContext context)
    {
        this.context = context;
        this.builder = new StringCreateTableQueryBuilder(context);
        ModelSchema<T>.Configure(this.builder, context.Cache);
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> IfNotExists()
    {
        this.builder.IfNotExists();
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> Column<TValue>(
        Expression<Func<T, TValue>> property,
        ColumnType type,
        bool? nullable = null,
        int? length = null,
        int? precision = null,
        int? scale = null)
    {
        this.builder.ConfigureColumn(ModelMetadata<T>.GetColumnName(property, this.context.Cache), type, nullable, length, precision, scale);
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> PrimaryKey(params Expression<Func<T, object?>>[] properties)
    {
        this.builder.PrimaryKey(this.Names(properties));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> AutoIncrement<TValue>(Expression<Func<T, TValue>> property)
    {
        this.builder.AutoIncrement(ModelMetadata<T>.GetColumnName(property, this.context.Cache));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> Unique(params Expression<Func<T, object?>>[] properties)
    {
        this.builder.Unique(this.Names(properties));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> Default<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        this.builder.Default(ModelMetadata<T>.GetColumnName(property, this.context.Cache), value);
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> ForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        Expression<Func<T, object?>>[] properties,
        params Expression<Func<TReferenced, object?>>[] referencedProperties)
    {
        Guard.NotNull(referencedProperties);
        this.builder.ForeignKey(
            this.Names(properties),
            ModelMetadata<TReferenced>.GetTableName(this.context.Cache),
            referencedProperties.Select(property => ModelMetadata<TReferenced>.GetColumnName(property, this.context.Cache)).ToArray());
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return this.builder.Build();
    }

    /// <summary>
    /// Resolves mapped column names from property selectors.
    /// </summary>
    /// <param name="properties">The properties value.</param>
    /// <returns>The operation result.</returns>
    private string[] Names(Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        return properties.Select(property => ModelMetadata<T>.GetColumnName(property, this.context.Cache)).ToArray();
    }
}
