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

/// <summary>Resolves mapped properties for an index definition.</summary>
/// <typeparam name="T">The indexed model.</typeparam>
internal sealed class TypedCreateIndexQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : ICreateIndexQueryBuilder<T>
{
    private readonly QueryBuilderContext context;
    private readonly StringCreateIndexQueryBuilder builder;

    /// <summary>Initializes a new instance of the <see cref="TypedCreateIndexQueryBuilder{T}"/> class.</summary>
    /// <param name="context">The shared context.</param>
    /// <param name="name">The index name.</param>
    /// <param name="table">The optional table override.</param>
    /// <param name="schema">The optional schema override.</param>
    internal TypedCreateIndexQueryBuilder(QueryBuilderContext context, string name, string? table, string? schema)
    {
        this.context = context;
        var mapping = ModelMetadata<T>.GetTableName(context.Cache);
        this.builder = new StringCreateIndexQueryBuilder(context, name).Table(new TableName(table ?? mapping.Name, schema ?? mapping.Schema));
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder<T> Column<TValue>(Expression<Func<T, TValue>> property, SortDirection direction = SortDirection.Ascending)
    {
        this.builder.Column(this.Name(property), direction);
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder<T> Unique()
    {
        this.builder.Unique();
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder<T> IfNotExists()
    {
        this.builder.IfNotExists();
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.builder.Where(this.Name(property), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.builder.OrWhere(this.Name(property), @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build() => this.builder.Build();

    /// <inheritdoc />
    public QueryPlan BuildPlan() => this.builder.BuildPlan();

    private string Name<TValue>(Expression<Func<T, TValue>> property) => ModelMetadata<T>.GetColumnName(property, this.context.Cache);
}
