// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States;

using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Inserts;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Rendering.Caching;
using SqlQueryBuilderAot.Rendering.Plans;
using SqlQueryBuilderAot.Rendering.Queries;
using SqlQueryBuilderAot.Rendering.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.States.Schema;

/// <summary>
/// Holds the dialect and metadata cache shared by query builders.
/// </summary>
/// <param name="dialect">The SQL dialect used for rendering.</param>
/// <param name="cache">The SQL cache.</param>
/// <param name="metadataCache">The model metadata cache.</param>
internal sealed class QueryBuilderContext(ISqlDialect? dialect, IQueryCache cache, IMetadataCache metadataCache)
{
    private readonly ISqlDialect? renderingDialect = dialect;

    /// <summary>
    /// Gets the SQL dialect.
    /// </summary>
    internal ISqlDialect Dialect { get; } = dialect ?? new QueryPlanningDialect();

    /// <summary>Gets a value indicating whether this context is planning-only.</summary>
    internal bool IsPlanningOnly => this.renderingDialect is null;

    /// <summary>
    /// Gets the model metadata cache.
    /// </summary>
    internal IMetadataCache Cache { get; } = metadataCache;

    /// <summary>Gets or sets the BuildSelect value.</summary>
    /// <param name="query">The query value.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildSelect(QueryState query)
    {
        var plan = this.BuildSelectPlan(query);
        var shape = this.CreateKey("select");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.Select(query);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable SELECT plan.</summary>
    /// <param name="query">The resolved query snapshot.</param>
    /// <returns>The query plan.</returns>
    internal QueryPlan BuildSelectPlan(QueryState query) =>
        new SelectQueryPlan(query);

    /// <summary>Gets or sets the BuildInsert value.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="columns">The columns value.</param>
    /// <param name="rows">The rows value.</param>
    /// <param name="returning">The returning value.</param>
    /// <param name="conflict">The optional conflict action.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildInsert(
        TableName table, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows, IReadOnlyList<string> returning, InsertConflictClause? conflict)
    {
        var plan = this.BuildInsertPlan(table, columns, rows, returning, conflict);
        var shape = this.CreateKey("insert");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.Insert(table, columns, rows, returning, conflict);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable INSERT plan.</summary>
    /// <param name="table">The destination table.</param>
    /// <param name="columns">The destination columns.</param>
    /// <param name="rows">The inserted value rows.</param>
    /// <param name="returning">The returned columns.</param>
    /// <param name="conflict">The optional conflict action.</param>
    /// <returns>The resolved INSERT plan.</returns>
    internal QueryPlan BuildInsertPlan(
        TableName table, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows, IReadOnlyList<string> returning, InsertConflictClause? conflict) =>
        new InsertQueryPlan(table, columns.ToArray(), rows.Select(row => row.ToArray()).ToArray(), returning.ToArray(), conflict);

    /// <summary>Gets or sets the BuildUpdate value.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="assignments">The assignments value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildUpdate(
        TableName table, IReadOnlyList<(string Column, object? Value)> assignments, WhereTerm[] conditions, IReadOnlyList<string> returning)
    {
        var plan = this.BuildUpdatePlan(table, assignments, conditions, returning);
        var shape = this.CreateKey("update");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.Update(table, assignments, conditions, returning);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable UPDATE plan.</summary>
    /// <param name="table">The destination table.</param>
    /// <param name="assignments">The column assignments.</param>
    /// <param name="conditions">The WHERE conditions.</param>
    /// <param name="returning">The returned columns.</param>
    /// <returns>The resolved UPDATE plan.</returns>
    internal QueryPlan BuildUpdatePlan(
        TableName table, IReadOnlyList<(string Column, object? Value)> assignments, WhereTerm[] conditions, IReadOnlyList<string> returning) =>
        new UpdateQueryPlan(
            table,
            assignments.Select(assignment => new UpdateAssignmentPlan(assignment.Column, assignment.Value)).ToArray(),
            conditions,
            returning.ToArray());

    /// <summary>Gets or sets the BuildDelete value.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildDelete(TableName table, WhereTerm[] conditions, IReadOnlyList<string> returning)
    {
        var plan = this.BuildDeletePlan(table, conditions, returning);
        var shape = this.CreateKey("delete");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.Delete(table, conditions, returning);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable DELETE plan.</summary>
    /// <param name="table">The destination table.</param>
    /// <param name="conditions">The WHERE conditions.</param>
    /// <param name="returning">The returned columns.</param>
    /// <returns>The resolved DELETE plan.</returns>
    internal QueryPlan BuildDeletePlan(TableName table, WhereTerm[] conditions, IReadOnlyList<string> returning) =>
        new DeleteQueryPlan(table, conditions, returning.ToArray());

    /// <summary>Gets or sets the BuildCreateTable value.</summary>
    /// <param name="table">The table value.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildCreateTable(CreateTableQueryState table)
    {
        CreateTableQueryRenderer.Validate(table, this.RequireRenderingDialect());
        var plan = this.BuildCreateTablePlan(table);
        var shape = this.CreateKey("create-table");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.CreateTable(table, this.Dialect);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable CREATE TABLE plan.</summary>
    /// <param name="table">The validated table definition.</param>
    /// <returns>The resolved CREATE TABLE plan.</returns>
    internal QueryPlan BuildCreateTablePlan(CreateTableQueryState table)
    {
        table.Validate();
        return new CreateTableQueryPlan(
            table.Table!,
            table.IfNotExists,
            table.Columns.ToArray(),
            table.PrimaryKey.ToArray(),
            table.GeneratedKey,
            table.UniqueConstraints.Select(columns => columns.ToArray()).ToArray(),
            table.ForeignKeys.ToArray());
    }

    /// <summary>Validates and renders an ALTER TABLE snapshot.</summary>
    /// <param name="table">The schema operation.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildAlterTable(AlterTableQueryState table)
    {
        AlterTableQueryRenderer.Validate(table, this.Dialect);
        var plan = this.BuildAlterTablePlan(table);
        var shape = this.CreateKey("alter-table");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.AlterTable(table, this.Dialect);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable ALTER TABLE plan.</summary>
    /// <param name="table">The schema operation.</param>
    /// <returns>The resolved ALTER TABLE plan.</returns>
    internal QueryPlan BuildAlterTablePlan(AlterTableQueryState table) =>
        new AlterTablePlan(table.Table, table.Action);

    /// <summary>Validates and renders an index definition.</summary>
    /// <param name="index">The index definition.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildCreateIndex(CreateIndexQueryState index)
    {
        CreateIndexQueryRenderer.Validate(index, this.RequireRenderingDialect());
        var plan = this.BuildCreateIndexPlan(index);
        var shape = this.CreateKey("create-index");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.CreateIndex(index, this.Dialect);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable CREATE INDEX plan.</summary>
    /// <param name="index">The validated index definition.</param>
    /// <returns>The resolved CREATE INDEX plan.</returns>
    internal QueryPlan BuildCreateIndexPlan(CreateIndexQueryState index)
    {
        if (index.Table is null)
        {
            throw new InvalidOperationException("CREATE INDEX requires a table.");
        }

        return new CreateIndexQueryPlan(
            index.Name,
            index.Table,
            index.Unique,
            index.IfNotExists,
            index.Columns.Select(column => new CreateIndexColumnPlan(column.Name, column.Direction)).ToArray(),
            index.Conditions.Select(condition => new CreateIndexConditionPlan(condition.Or, condition.Condition)).ToArray());
    }

    /// <summary>Validates and renders a DROP TABLE statement.</summary>
    /// <param name="table">The target table.</param>
    /// <param name="ifExists">Whether the table may be absent.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildDropTable(TableName table, bool ifExists)
    {
        DropQueryRenderer.ValidateTable(this.RequireRenderingDialect());
        var plan = this.BuildDropTablePlan(table, ifExists);
        var shape = this.CreateKey("drop-table");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.DropObject(table, null, ifExists);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable DROP TABLE plan.</summary>
    /// <param name="table">The table to drop.</param>
    /// <param name="ifExists">Whether absence is permitted.</param>
    /// <returns>The resolved DROP TABLE plan.</returns>
    internal QueryPlan BuildDropTablePlan(TableName table, bool ifExists) =>
        new DropTableQueryPlan(table, ifExists);

    /// <summary>Validates and renders a DROP INDEX statement.</summary>
    /// <param name="index">The target index.</param>
    /// <param name="table">The optional index owner.</param>
    /// <param name="ifExists">Whether the index may be absent.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildDropIndex(TableName index, TableName? table, bool ifExists)
    {
        DropQueryRenderer.ValidateIndex(table, ifExists, this.RequireRenderingDialect());
        var plan = this.BuildDropIndexPlan(index, table, ifExists);
        var shape = this.CreateKey("drop-index");
        if (shape is null)
        {
            return new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan);
        }

        shape.DropObject(index, table, ifExists);
        return this.Build(shape, () => new SqlQueryRenderer(this.RequireRenderingDialect()).Render(plan) as BuiltQuery
            ?? throw new InvalidOperationException("The query renderer returned an unexpected result type."));
    }

    /// <summary>Creates a serializable DROP INDEX plan.</summary>
    /// <param name="index">The index to drop.</param>
    /// <param name="table">The optional owning table.</param>
    /// <param name="ifExists">Whether absence is permitted.</param>
    /// <returns>The resolved DROP INDEX plan.</returns>
    internal QueryPlan BuildDropIndexPlan(TableName index, TableName? table, bool ifExists) =>
        new DropIndexQueryPlan(index, table, ifExists);

    private static CachedQueryPlan CreatePlan(BuiltQuery rendered)
    {
        var names = new string[rendered.QueryParameters.Count];
        var offsets = new int[rendered.QueryParameters.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = rendered.QueryParameters[index].Name;
            offsets[index] = rendered.QueryParameters[index].SqlOffset;
        }

        return new CachedQueryPlan(rendered.Sql, names, offsets);
    }

    private static BuiltQuery Bind(CachedQueryPlan plan, List<object?> values)
    {
        var parameters = new QueryParameter[plan.ParameterNames.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            parameters[index] = new QueryParameter(
                plan.ParameterNames[index],
                values[index] ?? DBNull.Value,
                plan.SqlOffsets[index]);
        }

        return new BuiltQuery(plan.Sql, parameters);
    }

    /// <summary>Gets or sets the CreateKey value.</summary>
    /// <param name="kind">The kind value.</param>
    /// <returns>The operation result.</returns>
    private QueryCacheKey? CreateKey(string kind)
    {
        if (cache is NoCacheQueryCache)
        {
            return null;
        }

        // Custom dialects can be mutable; their SQL cannot safely be keyed by type or identity.
        var dialectKey = (this.RequireRenderingDialect() as IDialectCapabilities)?.CacheKey;
        return dialectKey is null ? null : new QueryCacheKey(dialectKey, kind);
    }

    /// <summary>Gets or sets the Build value.</summary>
    /// <param name="shape">The shape value.</param>
    /// <param name="render">The render value.</param>
    /// <returns>The operation result.</returns>
    private IBuiltQuery Build(QueryCacheKey shape, Func<BuiltQuery> render)
    {
        var key = shape.Key;
        var plan = cache.GetOrAdd(key, () => CreatePlan(render()));
        if (plan.ParameterNames.Length != shape.Values.Count
            || plan.SqlOffsets.Length != shape.Values.Count)
        {
            throw new InvalidOperationException("The cached SQL parameter layout does not match the query shape.");
        }

        return Bind(plan, shape.Values);
    }

    private ISqlDialect RequireRenderingDialect() =>
        this.renderingDialect
        ?? throw new InvalidOperationException(
            "This SqlQueryBuilder is dialect-neutral. Use BuildPlan() with a SqlQueryPipeline or construct SqlQueryBuilder with a dialect.");
}
