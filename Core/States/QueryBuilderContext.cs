// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States;

using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;

/// <summary>
/// Holds the dialect and metadata cache shared by query builders.
/// </summary>
/// <param name="dialect">The SQL dialect used for rendering.</param>
/// <param name="cache">The SQL cache.</param>
/// <param name="metadataCache">The model metadata cache.</param>
internal sealed class QueryBuilderContext(ISqlDialect dialect, IQueryCache cache, IMetadataCache metadataCache)
{
    /// <summary>
    /// Gets the SQL dialect.
    /// </summary>
    internal ISqlDialect Dialect { get; } = dialect;

    /// <summary>
    /// Gets the model metadata cache.
    /// </summary>
    internal IMetadataCache Cache { get; } = metadataCache;

    /// <summary>Gets or sets the BuildSelect value.</summary>
    /// <param name="query">The query value.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildSelect(QueryState query)
    {
        var shape = this.CreateKey("select");
        if (shape is null)
        {
            return QueryRenderer.Build(query, this.Dialect);
        }

        shape.Select(query);
        return this.Build(shape, () => QueryRenderer.Build(query, this.Dialect));
    }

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
        var shape = this.CreateKey("insert");
        if (shape is null)
        {
            return WriteQueryRenderer.Insert(table, columns, rows, returning, conflict, this.Dialect);
        }

        shape.Insert(table, columns, rows, returning, conflict);
        return this.Build(shape, () => WriteQueryRenderer.Insert(table, columns, rows, returning, conflict, this.Dialect));
    }

    /// <summary>Gets or sets the BuildUpdate value.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="assignments">The assignments value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildUpdate(
        TableName table, IReadOnlyList<(string Column, object? Value)> assignments, WhereTerm[] conditions, IReadOnlyList<string> returning)
    {
        var shape = this.CreateKey("update");
        if (shape is null)
        {
            return WriteQueryRenderer.Update(table, assignments, conditions, returning, this.Dialect);
        }

        shape.Update(table, assignments, conditions, returning);
        return this.Build(shape, () => WriteQueryRenderer.Update(table, assignments, conditions, returning, this.Dialect));
    }

    /// <summary>Gets or sets the BuildDelete value.</summary>
    /// <param name="table">The table value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildDelete(TableName table, WhereTerm[] conditions, IReadOnlyList<string> returning)
    {
        var shape = this.CreateKey("delete");
        if (shape is null)
        {
            return WriteQueryRenderer.Delete(table, conditions, returning, this.Dialect);
        }

        shape.Delete(table, conditions, returning);
        return this.Build(shape, () => WriteQueryRenderer.Delete(table, conditions, returning, this.Dialect));
    }

    /// <summary>Gets or sets the BuildCreateTable value.</summary>
    /// <param name="table">The table value.</param>
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildCreateTable(CreateTableQueryState table)
    {
        var shape = this.CreateKey("create-table");
        if (shape is null)
        {
            return CreateTableQueryRenderer.Build(table, this.Dialect);
        }

        if (this.Dialect is MySqlDialect)
        {
            MySqlDialect.ValidateTable(table);
        }
        else if (this.Dialect is MariaDbDialect)
        {
            MySqlDialect.ValidateTable(table, "MariaDB", validateUniqueKeys: false);
        }

        shape.CreateTable(table, this.Dialect);
        return this.Build(shape, () => CreateTableQueryRenderer.Build(table, this.Dialect));
    }

    /// <summary>Validates and renders an ALTER TABLE snapshot.</summary>
    /// <param name="table">The schema operation.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildAlterTable(AlterTableQueryState table)
    {
        AlterTableQueryRenderer.Validate(table, this.Dialect);
        var shape = this.CreateKey("alter-table");
        if (shape is null)
        {
            return AlterTableQueryRenderer.Build(table, this.Dialect);
        }

        shape.AlterTable(table, this.Dialect);
        return this.Build(shape, () => AlterTableQueryRenderer.Build(table, this.Dialect));
    }

    /// <summary>Validates and renders an index definition.</summary>
    /// <param name="index">The index definition.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildCreateIndex(CreateIndexQueryState index)
    {
        CreateIndexQueryRenderer.Validate(index, this.Dialect);
        var shape = this.CreateKey("create-index");
        if (shape is null)
        {
            return CreateIndexQueryRenderer.Build(index, this.Dialect);
        }

        shape.CreateIndex(index, this.Dialect);
        return this.Build(shape, () => CreateIndexQueryRenderer.Build(index, this.Dialect));
    }

    /// <summary>Validates and renders a DROP TABLE statement.</summary>
    /// <param name="table">The target table.</param>
    /// <param name="ifExists">Whether the table may be absent.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildDropTable(TableName table, bool ifExists)
    {
        DropQueryRenderer.ValidateTable(this.Dialect);
        var shape = this.CreateKey("drop-table");
        if (shape is null)
        {
            return DropQueryRenderer.Table(table, ifExists, this.Dialect);
        }

        shape.DropObject(table, null, ifExists);
        return this.Build(shape, () => DropQueryRenderer.Table(table, ifExists, this.Dialect));
    }

    /// <summary>Validates and renders a DROP INDEX statement.</summary>
    /// <param name="index">The target index.</param>
    /// <param name="table">The optional index owner.</param>
    /// <param name="ifExists">Whether the index may be absent.</param>
    /// <returns>The rendered statement.</returns>
    internal IBuiltQuery BuildDropIndex(TableName index, TableName? table, bool ifExists)
    {
        DropQueryRenderer.ValidateIndex(table, ifExists, this.Dialect);
        var shape = this.CreateKey("drop-index");
        if (shape is null)
        {
            return DropQueryRenderer.Index(index, table, ifExists, this.Dialect);
        }

        shape.DropObject(index, table, ifExists);
        return this.Build(shape, () => DropQueryRenderer.Index(index, table, ifExists, this.Dialect));
    }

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
        var dialectKey = this.Dialect switch
        {
            SqliteDialect => "sqlite",
            PostgreSqlDialect => "postgresql",
            MySqlDialect => "mysql",
            MariaDbDialect => "mariadb",
            _ => null,
        };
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
}
