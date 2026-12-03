// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Writes;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Builders.Untyped.Writes;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the TypedInsertQueryBuilder value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class TypedInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> :
    IInsertQueryBuilder<T>, ISingleRowInsertQueryBuilder<T>, IInsertColumnsQueryBuilder<T>,
    IMultiRowInsertQueryBuilder<T>, IInsertReturningQueryBuilder<T>,
    IInsertConflictQueryBuilder<T>, IUpsertSetQueryBuilder<T>, IUpsertUpdateQueryBuilder<T>
{
    private readonly QueryBuilderContext context;

    private readonly StringInsertQueryBuilder builder;

    private readonly List<PropertyInfo> properties = [];

    private bool hasRows;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedInsertQueryBuilder{T}"/> class.
    /// Initializes an INSERT builder for the mapped model.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal TypedInsertQueryBuilder(QueryBuilderContext context)
    {
        this.context = context;
        this.builder = new StringInsertQueryBuilder(context);
        this.builder.Into(ModelMetadata<T>.GetTableName(context.Cache));
    }

    /// <inheritdoc />
    public IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        if (this.hasRows)
        {
            throw new InvalidOperationException("Insert columns cannot be changed after adding rows.");
        }

        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, this.context.Cache)).ToArray();
        var selectedProperties = properties.Select(ModelMetadata<T>.GetProperty).ToArray();
        this.builder.Columns(columns);
        this.properties.AddRange(selectedProperties);
        return this;
    }

    /// <inheritdoc />
    public ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        this.builder.Value(ModelMetadata<T>.GetColumnName(property, this.context.Cache), value);
        return this;
    }

    /// <inheritdoc />
    public ISingleRowInsertQueryBuilder<T> ValueJson(Expression<Func<T, object?>> property, string? json)
    {
        this.builder.ValueJson(ModelMetadata<T>.GetColumnName(property, this.context.Cache), json);
        return this;
    }

    /// <inheritdoc />
    public IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows)
    {
        Guard.NotNull(rows);
        if (this.properties.Count == 0)
        {
            throw new InvalidOperationException("Insert columns must be specified before adding rows.");
        }

        var values = rows.Select(row =>
        {
            Guard.NotNull(row);
            return this.properties.Select(property => property.GetValue(row)).ToArray();
        }).ToArray();
        if (values.Length == 0)
        {
            throw new ArgumentException("At least one insert row is required.", nameof(rows));
        }

        foreach (var row in values)
        {
            this.builder.Values(row);
        }

        this.hasRows = true;
        return this;
    }

    /// <inheritdoc />
    public IInsertConflictQueryBuilder<T> OnConflict(params Expression<Func<T, object?>>[] properties)
    {
        this.builder.OnConflict(this.ColumnNames(properties));
        return this;
    }

    /// <inheritdoc />
    public IUpsertSetQueryBuilder<T> OnDuplicateKeyUpdate()
    {
        this.builder.OnDuplicateKeyUpdate();
        return this;
    }

    /// <inheritdoc />
    public IInsertReturningQueryBuilder<T> DoNothing()
    {
        this.builder.DoNothing();
        return this;
    }

    /// <inheritdoc />
    public IUpsertSetQueryBuilder<T> DoUpdate()
    {
        this.builder.DoUpdate();
        return this;
    }

    /// <inheritdoc />
    public IUpsertUpdateQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        this.builder.Set(ModelMetadata<T>.GetColumnName(property, this.context.Cache), value);
        return this;
    }

    /// <inheritdoc />
    public IUpsertUpdateQueryBuilder<T> SetFromInserted(params Expression<Func<T, object?>>[] properties)
    {
        this.builder.SetFromInserted(this.ColumnNames(properties));
        return this;
    }

    /// <inheritdoc />
    public IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, this.context.Cache)).ToArray();
        this.builder.Returning(columns);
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

    private string[] ColumnNames(Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        return properties.Select(property => ModelMetadata<T>.GetColumnName(property, this.context.Cache)).ToArray();
    }
}
