// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States;

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SqlQueryBuilderAot.Caching;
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
    // Keep parameter layouts only while their cached SQL strings remain alive.
    private static readonly ConditionalWeakTable<string, ConcurrentDictionary<string, ParameterLayout>> Layouts = new();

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
    /// <returns>The operation result.</returns>
    internal IBuiltQuery BuildInsert(TableName table, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows, IReadOnlyList<string> returning)
    {
        var shape = this.CreateKey("insert");
        if (shape is null)
        {
            return WriteQueryRenderer.Insert(table, columns, rows, returning, this.Dialect);
        }

        shape.Insert(table, columns, rows, returning);
        return this.Build(shape, () => WriteQueryRenderer.Insert(table, columns, rows, returning, this.Dialect));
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
        BuiltQuery? rendered = null;
        var sql = cache.GetOrAdd(key, () =>
        {
            rendered = render();
            var factoryLayouts = Layouts.GetValue(rendered.Sql, static _ => new ConcurrentDictionary<string, ParameterLayout>(StringComparer.Ordinal));
            factoryLayouts[key] = new ParameterLayout(
                rendered.QueryParameters.Select(parameter => parameter.Name).ToArray(),
                rendered.QueryParameters.Select(parameter => parameter.SqlOffset).ToArray());
            return rendered.Sql;
        });

        var layouts = Layouts.GetValue(sql, static _ => new ConcurrentDictionary<string, ParameterLayout>(StringComparer.Ordinal));
        if (!layouts.TryGetValue(key, out var layout))
        {
            // External caches may return SQL created elsewhere or a fresh string instance.
            rendered ??= render();
            if (!string.Equals(sql, rendered.Sql, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The cached SQL does not match the query shape.");
            }

            layout = layouts.GetOrAdd(key, new ParameterLayout(
                rendered.QueryParameters.Select(parameter => parameter.Name).ToArray(),
                rendered.QueryParameters.Select(parameter => parameter.SqlOffset).ToArray()));
        }

        if (layout.Names.Length != shape.Values.Count)
        {
            throw new InvalidOperationException("The cached SQL parameter layout does not match the query shape.");
        }

        var parameters = new QueryParameter[layout.Names.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            parameters[index] = new QueryParameter(layout.Names[index], shape.Values[index] ?? DBNull.Value, layout.Offsets[index]);
        }

        return new BuiltQuery(sql, parameters);
    }

    /// <summary>Gets or sets the ParameterLayout value.</summary>
    /// <param name="Names">The names value.</param>
    /// <param name="Offsets">The offsets value.</param>
    private sealed record ParameterLayout(string[] Names, int[] Offsets);
}
