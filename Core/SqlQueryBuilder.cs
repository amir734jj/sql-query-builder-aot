// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot;

using SqlQueryBuilderAot.Builders;
using SqlQueryBuilderAot.Builders.Typed.Queries;
using SqlQueryBuilderAot.Builders.Typed.Schema;
using SqlQueryBuilderAot.Builders.Typed.Writes;
using SqlQueryBuilderAot.Builders.Untyped.Queries;
using SqlQueryBuilderAot.Builders.Untyped.Schema;
using SqlQueryBuilderAot.Builders.Untyped.Writes;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>
/// Creates query builders using a shared SQL dialect and caches.
/// </summary>
public sealed class SqlQueryBuilder
{
    private readonly QueryBuilderContext context;

    /// <summary>
    /// Initializes a new instance of the <see cref="SqlQueryBuilder"/> class.
    /// Creates a query factory using the specified dialect and optional caches.
    /// </summary>
    /// <param name="dialect">The SQL dialect used to render queries.</param>
    /// <param name="queryCache">The cache used for rendered SQL; defaults to a new <see cref="DictionaryQueryCache"/>.</param>
    /// <param name="metadataCache">The cache used for model metadata; defaults to a new <see cref="DictionaryMetadataCache"/>.</param>
    // Expression factories discover decimal operators and conversions by reflection.
    [DynamicDependency("op_Addition", typeof(decimal))]
    [DynamicDependency("op_Subtraction", typeof(decimal))]
    [DynamicDependency("op_Multiply", typeof(decimal))]
    [DynamicDependency("op_Division", typeof(decimal))]
    [DynamicDependency("op_Implicit", typeof(decimal))]
    [DynamicDependency("op_Equality", typeof(decimal))]
    [DynamicDependency("op_Inequality", typeof(decimal))]
    [DynamicDependency("op_LessThan", typeof(decimal))]
    [DynamicDependency("op_LessThanOrEqual", typeof(decimal))]
    [DynamicDependency("op_GreaterThan", typeof(decimal))]
    [DynamicDependency("op_GreaterThanOrEqual", typeof(decimal))]
    public SqlQueryBuilder(ISqlDialect dialect, IQueryCache? queryCache = null, IMetadataCache? metadataCache = null)
    {
        Guard.NotNull(dialect);
        this.context = new QueryBuilderContext(
            dialect,
            queryCache ?? new DictionaryQueryCache(),
            metadataCache ?? new DictionaryMetadataCache());
    }

    /// <summary>Initializes a new instance of the <see cref="SqlQueryBuilder"/> class.</summary>
    public SqlQueryBuilder()
    {
        this.context = new QueryBuilderContext(
            null,
            new NoCacheQueryCache(),
            new DictionaryMetadataCache());
    }

    /// <summary>Initializes a new instance of the <see cref="SqlQueryBuilder"/> class.</summary>
    /// <param name="queryCache">The query-plan cache used by direct rendering.</param>
    /// <param name="metadataCache">The cache used for model metadata.</param>
    public SqlQueryBuilder(IQueryCache? queryCache, IMetadataCache? metadataCache)
    {
        this.context = new QueryBuilderContext(
            null,
            queryCache ?? new NoCacheQueryCache(),
            metadataCache ?? new DictionaryMetadataCache());
    }

    /// <summary>
    /// Creates a CREATE TABLE builder using the configured dialect and cache.
    /// </summary>
    /// <returns>A name-based CREATE TABLE builder.</returns>
    public ICreateTableQueryBuilder CreateTable()
    {
        return new StringCreateTableQueryBuilder(this.context);
    }

    /// <summary>Creates a name-based CREATE INDEX builder.</summary>
    /// <param name="name">The literal index name.</param>
    /// <returns>An index builder.</returns>
    public ICreateIndexQueryBuilder CreateIndex(string name)
    {
        return new StringCreateIndexQueryBuilder(this.context, name);
    }

    /// <summary>Creates a CREATE INDEX builder for a mapped model.</summary>
    /// <typeparam name="T">The indexed model.</typeparam>
    /// <param name="name">The literal index name.</param>
    /// <param name="table">An optional table name override.</param>
    /// <param name="schema">An optional schema name override.</param>
    /// <returns>A typed index builder.</returns>
    public ICreateIndexQueryBuilder<T> CreateIndex<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        string name, string? table = null, string? schema = null)
    {
        return new TypedCreateIndexQueryBuilder<T>(this.context, name, table, schema);
    }

    /// <summary>Creates a name-based DROP TABLE builder.</summary>
    /// <returns>A DROP TABLE builder.</returns>
    public IDropTableQueryBuilder CreateDropTable()
    {
        return new DropTableQueryBuilder(this.context);
    }

    /// <summary>Creates a DROP TABLE builder for a mapped model.</summary>
    /// <typeparam name="T">The model identifying the table.</typeparam>
    /// <param name="table">An optional table name override.</param>
    /// <param name="schema">An optional schema name override.</param>
    /// <returns>A DROP TABLE builder.</returns>
    public IDropTableReadyQueryBuilder CreateDropTable<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        string? table = null, string? schema = null)
    {
        var mapping = ModelMetadata<T>.GetTableName(this.context.Cache);
        return new DropTableQueryBuilder(this.context).Table(new TableName(table ?? mapping.Name, schema ?? mapping.Schema));
    }

    /// <summary>Creates a name-based DROP INDEX builder.</summary>
    /// <param name="name">The literal index name.</param>
    /// <param name="schema">The optional literal index schema.</param>
    /// <returns>A DROP INDEX builder.</returns>
    public IDropIndexQueryBuilder CreateDropIndex(string name, string? schema = null)
    {
        return new DropIndexQueryBuilder(this.context, name, schema);
    }

    /// <summary>Creates a DROP INDEX builder for a mapped table.</summary>
    /// <typeparam name="T">The model identifying the indexed table.</typeparam>
    /// <param name="name">The literal index name.</param>
    /// <param name="table">An optional table name override.</param>
    /// <param name="schema">An optional schema name override.</param>
    /// <returns>A DROP INDEX builder.</returns>
    public IDropIndexQueryBuilder CreateDropIndex<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        string name, string? table = null, string? schema = null)
    {
        var mapping = ModelMetadata<T>.GetTableName(this.context.Cache);
        return new DropIndexQueryBuilder(this.context, name).Table(new TableName(table ?? mapping.Name, schema ?? mapping.Schema));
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
