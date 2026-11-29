// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot;

using SqlQueryBuilderAot.Builders;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>
/// Creates query builders using a shared SQL dialect and caches.
/// </summary>
public sealed class SqlQueryBuilder
{
    private readonly QueryBuilderContext context;

    /// <summary>
    /// Initializes a new instance of the <see cref="SqlQueryBuilder"/> class.
    /// Creates a query factory using the specified dialect and cache.
    /// </summary>
    /// <param name="dialect">The SQL dialect used to render queries.</param>
    /// <param name="cache">The cache used for rendered SQL.</param>
    /// <param name="metadataCache">The cache used for model metadata.</param>
    public SqlQueryBuilder(ISqlDialect dialect, IQueryCache cache, IMetadataCache metadataCache)
    {
        Guard.NotNull(dialect);
        Guard.NotNull(cache);
        Guard.NotNull(metadataCache);
        this.context = new QueryBuilderContext(dialect, cache, metadataCache);
    }

    /// <summary>
    /// Creates a CREATE TABLE builder using the configured dialect and cache.
    /// </summary>
    /// <returns>A name-based CREATE TABLE builder.</returns>
    public ICreateTableQueryBuilder CreateTable()
    {
        return new StringCreateTableQueryBuilder(this.context);
    }

    /// <summary>Creates a name-based builder for one ALTER TABLE operation.</summary>
    /// <returns>An ALTER TABLE builder.</returns>
    public IAlterTableQueryBuilder CreateAlterTable()
    {
        return new StringAlterTableQueryBuilder(this.context);
    }

    /// <summary>Creates a builder for one ALTER TABLE operation on a mapped model.</summary>
    /// <typeparam name="T">The model identifying the table and columns.</typeparam>
    /// <returns>A typed ALTER TABLE builder.</returns>
    public IAlterTableQueryBuilder<T> CreateAlterTable<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedAlterTableQueryBuilder<T>(this.context);
    }

    /// <summary>
    /// Creates a CREATE TABLE builder using the configured dialect and cache.
    /// </summary>
    /// <typeparam name="T">The model used to identify the table and columns.</typeparam>
    /// <param name="table">An optional literal table name overriding the model mapping.</param>
    /// <param name="schema">An optional literal schema name overriding the model mapping.</param>
    /// <returns>A typed CREATE TABLE builder.</returns>
    public ICreateTableQueryBuilder<T> CreateTable<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(string? table = null, string? schema = null)
    {
        return new TypedCreateTableQueryBuilder<T>(this.context, table, schema);
    }

    /// <summary>
    /// Creates a SELECT builder using the configured dialect and cache.
    /// </summary>
    /// <returns>A name-based SELECT builder.</returns>
    public ISelectQueryBuilder CreateSelect()
    {
        return new StringSelectQueryBuilder(this.context);
    }

    /// <summary>
    /// Creates a SELECT builder using the configured dialect and cache.
    /// </summary>
    /// <typeparam name="T">The model used to identify the source table and columns.</typeparam>
    /// <returns>A typed SELECT builder.</returns>
    public ISelectQueryBuilder<T> CreateSelect<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedSelectQueryBuilder<T>(this.context);
    }

    /// <summary>
    /// Creates an INSERT builder using the configured dialect and cache.
    /// </summary>
    /// <returns>A name-based INSERT builder.</returns>
    public IInsertQueryBuilder CreateInsert()
    {
        return new StringInsertQueryBuilder(this.context);
    }

    /// <summary>
    /// Creates an INSERT builder using the configured dialect and cache.
    /// </summary>
    /// <typeparam name="T">The model used to identify the table and columns.</typeparam>
    /// <returns>A typed INSERT builder.</returns>
    public IInsertQueryBuilder<T> CreateInsert<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedInsertQueryBuilder<T>(this.context);
    }

    /// <summary>
    /// Creates an UPDATE builder using the configured dialect and cache.
    /// </summary>
    /// <returns>A name-based UPDATE builder.</returns>
    public IUpdateQueryBuilder CreateUpdate()
    {
        return new StringUpdateQueryBuilder(this.context);
    }

    /// <summary>
    /// Creates an UPDATE builder using the configured dialect and cache.
    /// </summary>
    /// <typeparam name="T">The model used to identify the table and columns.</typeparam>
    /// <returns>A typed UPDATE builder.</returns>
    public IUpdateQueryBuilder<T> CreateUpdate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedUpdateQueryBuilder<T>(this.context);
    }

    /// <summary>
    /// Creates a DELETE builder using the configured dialect and cache.
    /// </summary>
    /// <returns>A name-based DELETE builder.</returns>
    public IDeleteQueryBuilder CreateDelete()
    {
        return new StringDeleteQueryBuilder(this.context);
    }

    /// <summary>
    /// Creates a DELETE builder using the configured dialect and cache.
    /// </summary>
    /// <typeparam name="T">The model used to identify the table and columns.</typeparam>
    /// <returns>A typed DELETE builder.</returns>
    public IDeleteQueryBuilder<T> CreateDelete<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
    {
        return new TypedDeleteQueryBuilder<T>(this.context);
    }
}
