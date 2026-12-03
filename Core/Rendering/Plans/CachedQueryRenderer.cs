// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Plans;

using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Rendering.Caching;
using SqlQueryBuilderAot.States.Schema;

/// <summary>Renders plans while reusing dialect-specific SQL layouts from the configured cache.</summary>
/// <param name="cache">The SQL-plan cache.</param>
/// <param name="renderer">The target dialect renderer.</param>
internal sealed class CachedQueryRenderer(IQueryCache cache, SqlQueryRenderer renderer)
{
    /// <summary>Renders a plan through the configured query cache.</summary>
    /// <param name="plan">The immutable plan.</param>
    /// <returns>The rendered query.</returns>
    internal IBuiltQuery Render(QueryPlan plan)
    {
        var dialectKey = (renderer.Dialect as IDialectCapabilities)?.CacheKey;
        var shape = dialectKey is null ? null : CreateShape(plan, dialectKey, renderer.Dialect);
        if (shape is null)
        {
            return renderer.Render(plan);
        }

        var cached = cache.GetOrAdd(
            shape.Key,
            () => CreatePlan(renderer.Render(plan) as BuiltQuery
                ?? throw new InvalidOperationException("The query renderer returned an unexpected result type.")));
        if (cached.ParameterNames.Length != shape.Values.Count || cached.SqlOffsets.Length != shape.Values.Count)
        {
            throw new InvalidOperationException("The cached SQL parameter layout does not match the query plan.");
        }

        var parameters = new QueryParameter[cached.ParameterNames.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            parameters[index] = new QueryParameter(
                cached.ParameterNames[index],
                shape.Values[index] ?? DBNull.Value,
                cached.SqlOffsets[index]);
        }

        return new BuiltQuery(cached.Sql, parameters);
    }

    private static QueryCacheKey? CreateShape(QueryPlan plan, string dialectKey, ISqlDialect dialect)
    {
        var shape = new QueryCacheKey(dialectKey, plan.Kind.ToString());
        switch (plan)
        {
            case SelectQueryPlan select:
                shape.Select(select.Query);
                break;
            case InsertQueryPlan insert:
                shape.Insert(insert.Table, insert.Columns, insert.Rows, insert.Returning, insert.Conflict);
                break;
            case UpdateQueryPlan update:
                shape.Update(
                    update.Table,
                    update.Assignments.Select(assignment => (assignment.Column, assignment.Value)).ToArray(),
                    update.Conditions,
                    update.Returning);
                break;
            case DeleteQueryPlan delete:
                shape.Delete(delete.Table, delete.Conditions, delete.Returning);
                break;
            case CreateTableQueryPlan createTable:
                var table = new CreateTableQueryState
                {
                    Table = createTable.Table,
                    IfNotExists = createTable.IfNotExists,
                    PrimaryKey = createTable.PrimaryKey,
                    GeneratedKey = createTable.GeneratedKey,
                };
                table.Columns.AddRange(createTable.Columns);
                table.UniqueConstraints.AddRange(createTable.UniqueConstraints);
                table.ForeignKeys.AddRange(createTable.ForeignKeys);
                shape.CreateTable(table, dialect);
                break;
            case CreateIndexQueryPlan createIndex:
                var index = new CreateIndexQueryState(createIndex.Name)
                {
                    Table = createIndex.Table,
                    Unique = createIndex.Unique,
                    IfNotExists = createIndex.IfNotExists,
                };
                index.Columns.AddRange(createIndex.Columns.Select(column => (column.Name, column.Direction)));
                index.Conditions.AddRange(
                    createIndex.Conditions.Select(condition => (condition.Or, condition.Condition)));
                shape.CreateIndex(index, dialect);
                break;
            case AlterTablePlan alter:
                shape.AlterTable(new AlterTableQueryState(alter.Table, alter.Action), dialect);
                break;
            case DropTableQueryPlan drop:
                shape.DropObject(drop.Table, null, drop.IfExists);
                break;
            case DropIndexQueryPlan drop:
                shape.DropObject(drop.Index, drop.Table, drop.IfExists);
                break;
            default:
                return null;
        }

        return shape;
    }

    private static CachedQueryPlan CreatePlan(BuiltQuery query)
    {
        var names = new string[query.QueryParameters.Count];
        var offsets = new int[query.QueryParameters.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = query.QueryParameters[index].Name;
            offsets[index] = query.QueryParameters[index].SqlOffset;
        }

        return new CachedQueryPlan(query.Sql, names, offsets);
    }
}
