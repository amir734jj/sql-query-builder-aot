// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Schema;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Untyped.Schema;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the TypedCreateTableQueryBuilder value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class TypedCreateTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : ICreateTableQueryBuilder<T>
{
    private readonly QueryBuilderContext context;

    private readonly StringCreateTableQueryBuilder builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedCreateTableQueryBuilder{T}"/> class.
    /// Initializes a CREATE TABLE builder for the mapped or specified table.
    /// </summary>
    /// <param name="context">The context value.</param>
    /// <param name="table">The optional literal table name.</param>
    /// <param name="schema">The optional literal schema name.</param>
    internal TypedCreateTableQueryBuilder(QueryBuilderContext context, string? table, string? schema)
    {
        this.context = context;
        this.builder = new StringCreateTableQueryBuilder(context);
        var mapping = ModelMetadata<T>.GetTableName(context.Cache);
        this.builder.Table(new TableName(table ?? mapping.Name, schema ?? mapping.Schema));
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
        bool nullable = true,
        int? length = null,
        int? precision = null,
        int? scale = null)
    {
        this.builder.Column(ModelMetadata<T>.GetColumnName(property, this.context.Cache), type, nullable, length, precision, scale);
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

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.builder.BuildPlan();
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
