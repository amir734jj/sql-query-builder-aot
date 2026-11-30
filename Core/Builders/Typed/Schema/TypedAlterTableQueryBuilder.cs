// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Schema;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Untyped.Schema;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Resolves mapped selectors for schema operations.</summary>
/// <typeparam name="T">The mapped model.</typeparam>
internal sealed class TypedAlterTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IAlterTableQueryBuilder<T>
{
    private readonly QueryBuilderContext context;
    private readonly StringAlterTableQueryBuilder builder;

    /// <summary>Initializes a new instance of the <see cref="TypedAlterTableQueryBuilder{T}"/> class.</summary>
    /// <param name="context">The shared dialect and caches.</param>
    internal TypedAlterTableQueryBuilder(QueryBuilderContext context)
    {
        this.context = context;
        this.builder = new StringAlterTableQueryBuilder(context).Table(ModelMetadata<T>.GetTableName(context.Cache));
    }

    /// <inheritdoc />
    public IAlterTableColumnQueryBuilder AddColumn<TValue>(Expression<Func<T, TValue>> property, ColumnType type, bool nullable = true, int? length = null, int? precision = null, int? scale = null)
    {
        return this.builder.AddColumn(this.Name(property), type, nullable, length, precision, scale);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder DropColumn<TValue>(Expression<Func<T, TValue>> property)
    {
        return this.builder.DropColumn(this.Name(property));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder RenameColumn<TValue>(Expression<Func<T, TValue>> property, string newName)
    {
        return this.builder.RenameColumn(this.Name(property), newName);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder RenameTable(string newName)
    {
        return this.builder.RenameTable(newName);
    }

    /// <inheritdoc />
    public IAlterTableColumnQueryBuilder ChangeColumn<TValue>(Expression<Func<T, TValue>> property, ColumnType type, bool nullable, int? length = null, int? precision = null, int? scale = null)
    {
        return this.builder.ChangeColumn(this.Name(property), type, nullable, length, precision, scale);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder ChangeColumnType<TValue>(Expression<Func<T, TValue>> property, ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        return this.builder.ChangeColumnType(this.Name(property), type, length, precision, scale);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder SetNullable<TValue>(Expression<Func<T, TValue>> property, bool nullable)
    {
        return this.builder.SetNullable(this.Name(property), nullable);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddPrimaryKey(string name, params Expression<Func<T, object?>>[] properties)
    {
        return this.builder.AddPrimaryKey(name, this.Names(properties));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddUnique(string name, params Expression<Func<T, object?>>[] properties)
    {
        return this.builder.AddUnique(name, this.Names(properties));
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        string name, Expression<Func<T, object?>>[] properties, params Expression<Func<TReferenced, object?>>[] referencedProperties)
    {
        Guard.NotNull(referencedProperties);
        return this.builder.AddForeignKey(
            name,
            this.Names(properties),
            ModelMetadata<TReferenced>.GetTableName(this.context.Cache),
            referencedProperties.Select(property => ModelMetadata<TReferenced>.GetColumnName(property, this.context.Cache)).ToArray());
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder AddConstraint<TValue>(string name, Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.builder.AddConstraint(name, this.Name(property), @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IAlterTableReadyQueryBuilder DropConstraint(string name, TableConstraintType type)
    {
        return this.builder.DropConstraint(name, type);
    }

    private string Name<TValue>(Expression<Func<T, TValue>> property)
    {
        return ModelMetadata<T>.GetColumnName(property, this.context.Cache);
    }

    private string[] Names(Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        return properties.Select(this.Name).ToArray();
    }
}
