// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

/// <summary>Tests JSON document writes, path updates, and predicates.</summary>
public sealed class JsonQueryBuilderTests
{
    /// <summary>Checks incoming JSON and NULL copies, composite keys, and explicit update parameters.</summary>
    /// <param name="dialectIndex">The built-in dialect.</param>
    /// <param name="cached">Whether to cache SQL shapes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    [Arguments(3, false)]
    [Arguments(3, true)]
    public async Task JsonUpsertsCopyIncomingDocumentsAcrossDialects(int dialectIndex, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var dialect = Dialect(dialectIndex);
        var factory = new SqlQueryBuilder(dialect, cache, new DictionaryMetadataCache());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Documents (Id INTEGER, Tenant INTEGER, Name TEXT, Other INTEGER, PRIMARY KEY (Id, Tenant));"
            + " INSERT INTO Documents VALUES (1, 1, '{}', 7), (1, 2, '{\"untouched\":true}', 8)";
        command.ExecuteNonQuery();
        var table = dialect.QuoteIdentifier("Documents");
        var id = dialect.QuoteIdentifier("Id");
        var tenant = dialect.QuoteIdentifier("Tenant");
        var name = dialect.QuoteIdentifier("Name");
        var other = dialect.QuoteIdentifier("Other");
        IBuiltQuery? first = null;
        foreach (var document in new[] { """{"name":"O'Brien @p3","enabled":true}""", """{"name":"Grace","enabled":false}""" })
        {
            var insert = factory.CreateInsert().Into("Documents").Value("Id", 1).Value("Tenant", 1).ValueJson("Name", document);
            var update = dialectIndex >= 2 ? insert.OnDuplicateKeyUpdate() : insert.OnConflict("Id", "Tenant").DoUpdate();
            var query = update.SetFromInserted("Name").Set("Other", null).Build();
            var action = dialectIndex >= 2
                ? $" ON DUPLICATE KEY UPDATE {name} = VALUES({name}), {other} = @p3"
                : $" ON CONFLICT ({id}, {tenant}) DO UPDATE SET {name} = excluded.{name}, {other} = @p3";
            await Assert.That(query.Sql).IsEqualTo(
                $"INSERT INTO {table} ({id}, {tenant}, {name}) VALUES (@p0, @p1, {JsonValue(dialectIndex, "@p2")})" + action);
            await Assert.That(query.Parameters.Count).IsEqualTo(4);
            await Assert.That(query.Parameters[2].Value).IsEqualTo(document);
            await Assert.That(query.Parameters[3].Value).IsEqualTo(DBNull.Value);
            if (cached && first is not null)
            {
                await Assert.That(ReferenceEquals(first.Sql, query.Sql)).IsTrue();
                await Assert.That(first.Parameters[2].Value).IsEqualTo("""{"name":"O'Brien @p3","enabled":true}""");
            }

            first = query;
            if (dialectIndex == 0)
            {
                SetCommand(command, query);
                await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
                command.CommandText = "SELECT Name FROM Documents WHERE Id = 1 AND Tenant = 1";
                await Assert.That(command.ExecuteScalar()).IsEqualTo(document);
                command.CommandText = "SELECT Other IS NULL FROM Documents WHERE Id = 1 AND Tenant = 1";
                await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(1);
                command.CommandText = "SELECT Name FROM Documents WHERE Id = 1 AND Tenant = 2";
                await Assert.That(command.ExecuteScalar()).IsEqualTo("""{"untouched":true}""");
            }
        }

        if (dialectIndex == 0)
        {
            var nullCopy = factory.CreateInsert().Into("Documents").Value("Id", 1).Value("Tenant", 1).Value("Name", null)
                .OnConflict("Id", "Tenant").DoUpdate().SetFromInserted("Name").Returning("Name").Build();
            SetCommand(command, nullCopy);
            await Assert.That(command.ExecuteScalar()).IsEqualTo(DBNull.Value);
        }
    }

    /// <summary>Checks case-only JSON column names merge only when they identify the same database column.</summary>
    /// <param name="dialectIndex">The built-in dialect.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task JsonPathUpdatesRespectDialectColumnIdentity(int dialectIndex)
    {
        var factory = new SqlQueryBuilder(Dialect(dialectIndex), new MemoryQueryCache(), new DictionaryMetadataCache());
        var name = dialectIndex >= 2 ? "`Name`" : "\"Name\"";
        var lowerName = dialectIndex >= 2 ? "`name`" : "\"name\"";
        var table = dialectIndex >= 2 ? "`PlainRow`" : "\"PlainRow\"";
        foreach (var value in new[] { "1", "2" })
        {
            var query = factory.CreateUpdate().Table("PlainRow")
                .SetJsonPath("Name", "$.first", value).SetJsonPath("name", "$.second", "true")
                .AllowAllRows().Build();
            var first = JsonSet(dialectIndex, name, "$.first", "first", JsonValue(dialectIndex, "@p0"));
            var second = JsonSet(dialectIndex, dialectIndex == 1 ? lowerName : first, "$.second", "second", JsonValue(dialectIndex, "@p1"));
            var assignments = dialectIndex == 1 ? $"{name} = {first}, {lowerName} = {second}" : $"{name} = {second}";
            await Assert.That(query.Sql).IsEqualTo($"UPDATE {table} SET {assignments}");
            await Assert.That(query.Parameters[0].Value).IsEqualTo(value);
            await Assert.That(query.Parameters[1].Value).IsEqualTo("true");
            if (dialectIndex == 0)
            {
                await using var connection = new SqliteConnection("Data Source=:memory:");
                connection.Open();
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE PlainRow (Name TEXT); INSERT INTO PlainRow VALUES ('{}')";
                command.ExecuteNonQuery();
                SetCommand(command, query);
                command.ExecuteNonQuery();
                command.CommandText = "SELECT Name FROM PlainRow";
                await Assert.That(command.ExecuteScalar()).IsEqualTo($"{{\"first\":{value},\"second\":true}}");
            }
        }
    }

    /// <summary>Checks dialect-specific SQL, parameter order, and cached JSON value rebinding.</summary>
    /// <param name="dialectIndex">The built-in dialect.</param>
    /// <param name="cached">Whether to cache SQL shapes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    [Arguments(3, false)]
    [Arguments(3, true)]
    public async Task JsonWritesAndPredicatesRenderAndCacheAcrossDialects(int dialectIndex, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(Dialect(dialectIndex), cache, new DictionaryMetadataCache());
        var table = dialectIndex >= 2 ? "`PlainRow`" : "\"PlainRow\"";
        var name = dialectIndex >= 2 ? "`Name`" : "\"Name\"";
        var id = dialectIndex >= 2 ? "`Id`" : "\"Id\"";
        const string document = """{"name":"O'Brien @p0","active":false}""";
        var insert = factory.CreateInsert<PlainRow>().Value(row => row.Id, 1).ValueJson(row => row.Name, document).Build();
        var untypedInsert = factory.CreateInsert().Into("PlainRow").Value("Id", 1).ValueJson("Name", document).Build();
        await Assert.That(insert.Sql).IsEqualTo($"INSERT INTO {table} ({id}, {name}) VALUES (@p0, {JsonValue(dialectIndex, "@p1")})");
        await Assert.That(untypedInsert.Sql).IsEqualTo(insert.Sql);
        await Assert.That(insert.Parameters[1].Value).IsEqualTo(document);
        await Assert.That(insert.ToString()!.Contains("""'{"name":"O''Brien @p0","active":false}'""")).IsTrue();

        var whole = factory.CreateUpdate<PlainRow>().SetJson(row => row.Name, document)
            .WhereJsonText(row => row.Name, "$.name", WhereOperator.Equal, "old").Build();
        var plainWhole = factory.CreateUpdate().Table("PlainRow").SetJson("Name", document)
            .WhereJsonText("Name", "$.name", WhereOperator.Equal, "old").Build();
        await Assert.That(whole.Sql).IsEqualTo(
            $"UPDATE {table} SET {name} = {JsonValue(dialectIndex, "@p0")} WHERE {JsonText(dialectIndex, name, "$.name", "name")} = @p1");
        await Assert.That(plainWhole.Sql).IsEqualTo(whole.Sql);
        var partial = factory.CreateUpdate<PlainRow>().SetJsonPath(row => row.Name, "$.name", "\"Ada\"")
            .SetJsonPath(row => row.Name, "$.active", "true")
            .WhereJsonText(row => row.Name, "$.name", WhereOperator.Equal, "old").Build();
        var firstSet = JsonSet(dialectIndex, name, "$.name", "name", JsonValue(dialectIndex, "@p0"));
        var secondSet = JsonSet(dialectIndex, firstSet, "$.active", "active", JsonValue(dialectIndex, "@p1"));
        await Assert.That(partial.Sql).IsEqualTo(
            $"UPDATE {table} SET {name} = {secondSet} WHERE {JsonText(dialectIndex, name, "$.name", "name")} = @p2");
        await Assert.That(partial.Parameters.Count).IsEqualTo(3);
        await Assert.That(partial.Parameters[0].Value).IsEqualTo("\"Ada\"");
        await Assert.That(partial.Parameters[1].Value).IsEqualTo("true");
        await Assert.That(partial.Parameters[2].Value).IsEqualTo("old");
        var repeated = factory.CreateUpdate<PlainRow>().SetJsonPath(row => row.Name, "$.name", "\"Grace\"")
            .SetJsonPath(row => row.Name, "$.active", "false")
            .WhereJsonText(row => row.Name, "$.name", WhereOperator.Equal, "new").Build();
        await Assert.That(repeated.Sql).IsEqualTo(partial.Sql);
        await Assert.That(repeated.Parameters[0].Value).IsEqualTo("\"Grace\"");
        await Assert.That(repeated.Parameters[2].Value).IsEqualTo("new");
        await Assert.That(partial.Parameters[0].Value).IsEqualTo("\"Ada\"");
        if (cached)
        {
            await Assert.That(ReferenceEquals(partial.Sql, repeated.Sql)).IsTrue();
        }

        var plain = factory.CreateUpdate<PlainRow>().Set(row => row.Name, document)
            .WhereJsonText(row => row.Name, "$.name", WhereOperator.Equal, "old").Build();
        await Assert.That(plain.Sql).IsEqualTo(
            $"UPDATE {table} SET {name} = @p0 WHERE {JsonText(dialectIndex, name, "$.name", "name")} = @p1");
        var changedPath = factory.CreateUpdate<PlainRow>().SetJsonPath(row => row.Name, "$.other", "\"Ada\"")
            .SetJsonPath(row => row.Name, "$.active", "true")
            .WhereJsonText(row => row.Name, "$.name", WhereOperator.Equal, "old").Build();
        await Assert.That(changedPath.Sql == partial.Sql).IsFalse();
        var root = factory.CreateUpdate<PlainRow>().SetJsonPath(row => row.Name, "$.discarded", "1")
            .SetJsonPath(row => row.Name, "$", document).SetJsonPath(row => row.Name, "$.active", "true")
            .Where(row => row.Id, WhereOperator.Equal, 1).Build();
        await Assert.That(root.Parameters.Count).IsEqualTo(3);
        await Assert.That(root.Parameters[0].Value).IsEqualTo(document);
        await Assert.That(root.Sql).IsEqualTo(
            $"UPDATE {table} SET {name} = {JsonSet(dialectIndex, JsonValue(dialectIndex, "@p0"), "$.active", "active", JsonValue(dialectIndex, "@p1"))} WHERE {id} = @p2");
        var replacement = factory.CreateUpdate<PlainRow>().SetJson(row => row.Name, document)
            .SetJsonPath(row => row.Name, "$.active", "true").Where(row => row.Id, WhereOperator.Equal, 1).Build();
        await Assert.That(replacement.Sql).IsEqualTo(root.Sql);
    }

    /// <summary>Executes JSON inserts, complete and partial updates, grouped filters, nulls, and deletion.</summary>
    /// <param name="typed">Whether to use mapped properties.</param>
    /// <param name="cached">Whether to use the SQL cache.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SqliteJsonWritesAndFiltersExecute(bool typed, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache, new DictionaryMetadataCache());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER PRIMARY KEY, Name TEXT)";
        command.ExecuteNonQuery();
        const string document = """{"customer":{"name":"Ada"},"active":false,"items":[{"name":"one"}]}""";
        for (var id = 1; id <= 3; id++)
        {
            var json = id == 1 ? document : id == 2 ? null : "null";
            var insert = typed
                ? factory.CreateInsert<PlainRow>().Value(row => row.Id, id).ValueJson(row => row.Name, json).Build()
                : factory.CreateInsert().Into("PlainRow").Value("Id", id).ValueJson("Name", json).Build();
            SetCommand(command, insert);
            await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        }

        var selected = typed
            ? factory.CreateSelect<PlainRow>().Select([row => row.Id])
                .Where(group => group.WhereJsonText(row => row.Name, "$.customer.name", WhereOperator.Equal, "Ada")
                    .WhereJsonText(row => row.Name, "$.active", WhereOperator.Equal, "false", or: true)).Build()
            : factory.CreateSelect().Select("Id").From("PlainRow")
                .Where(group => group.WhereJsonText("Name", "$.customer.name", WhereOperator.Equal, "Ada")
                    .WhereJsonText("Name", "$.active", WhereOperator.Equal, "false", or: true)).Build();
        SetCommand(command, selected);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(1);
        var partial = typed
            ? factory.CreateUpdate<PlainRow>().SetJsonPath(row => row.Name, "$.customer.name", "\"Grace\"")
                .SetJsonPath(row => row.Name, "$.active", "false").SetJsonPath(row => row.Name, "$.active", "true")
                .SetJsonPath(row => row.Name, "$.items[0].name", "\"updated\"")
                .SetJsonPath(row => row.Name, "$.object", "{\"x\":1}").SetJsonPath(row => row.Name, "$.nothing", "null")
                .WhereJsonText(row => row.Name, "$.customer.name", WhereOperator.Equal, "Ada").Returning(row => row.Id).Build()
            : factory.CreateUpdate().Table("PlainRow").SetJsonPath("Name", "$.customer.name", "\"Grace\"")
                .SetJsonPath("Name", "$.active", "false").SetJsonPath("Name", "$.active", "true")
                .SetJsonPath("Name", "$.items[0].name", "\"updated\"")
                .SetJsonPath("Name", "$.object", "{\"x\":1}").SetJsonPath("Name", "$.nothing", "null")
                .WhereJsonText("Name", "$.customer.name", WhereOperator.Equal, "Ada").Returning("Id").Build();
        SetCommand(command, partial);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(1);
        var extracted = factory.CreateSelect().SelectJsonText("Name", "$.customer.name", "Customer")
            .SelectJsonText("Name", "$.active", "Active").SelectJsonText("Name", "$.items[0].name", "Item")
            .SelectJsonText("Name", "$.object", "Object").SelectJsonText("Name", "$.nothing", "Nothing")
            .From("PlainRow").Where("Id", WhereOperator.Equal, 1).Build();
        SetCommand(command, extracted);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetString(0)).IsEqualTo("Grace");
            await Assert.That(reader.GetString(1)).IsEqualTo("true");
            await Assert.That(reader.GetString(2)).IsEqualTo("updated");
            await Assert.That(reader.GetString(3)).IsEqualTo("{\"x\":1}");
            await Assert.That(reader.IsDBNull(4)).IsTrue();
            await Assert.That(reader.Read()).IsFalse();
        }

        var whole = typed
            ? factory.CreateUpdate<PlainRow>().SetJson(row => row.Name, "{\"base\":1}")
                .SetJsonPath(row => row.Name, "$.child", "true")
                .WhereJsonText(row => row.Name, "$.customer.name", WhereOperator.Equal, "Grace").Build()
            : factory.CreateUpdate().Table("PlainRow").SetJson("Name", "{\"base\":1}")
                .SetJsonPath("Name", "$.child", "true")
                .WhereJsonText("Name", "$.customer.name", WhereOperator.Equal, "Grace").Build();
        SetCommand(command, whole);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        var root = typed
            ? factory.CreateUpdate<PlainRow>().SetJsonPath(row => row.Name, "$.discarded", "1")
                .SetJsonPath(row => row.Name, "$", "{\"root\":true}")
                .WhereJsonText(row => row.Name, "$.child", WhereOperator.Equal, "true").Build()
            : factory.CreateUpdate().Table("PlainRow").SetJsonPath("Name", "$.discarded", "1")
                .SetJsonPath("Name", "$", "{\"root\":true}")
                .WhereJsonText("Name", "$.child", WhereOperator.Equal, "true").Build();
        await Assert.That(root.Parameters.Count).IsEqualTo(2);
        SetCommand(command, root);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        var delete = typed
            ? factory.CreateDelete<PlainRow>().WhereJsonText(row => row.Name, "$.root", WhereOperator.Equal, "true").Build()
            : factory.CreateDelete().From("PlainRow").WhereJsonText("Name", "$.root", WhereOperator.Equal, "true").Build();
        SetCommand(command, delete);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        SetCommand(command, factory.CreateSelect().Select(AggregateFunction.Count).From("PlainRow")
            .WhereJsonText("Name", "$", WhereOperator.Equal, null).Build());
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(2);
        SetCommand(command, factory.CreateSelect().Select("Name").From("PlainRow").Where("Id", WhereOperator.Equal, 2).Build());
        await Assert.That(command.ExecuteScalar()).IsEqualTo(DBNull.Value);
        SetCommand(command, factory.CreateSelect().Select("Name").From("PlainRow").Where("Id", WhereOperator.Equal, 3).Build());
        await Assert.That(command.ExecuteScalar()).IsEqualTo("null");
        SetCommand(command, factory.CreateInsert().Into("PlainRow").Value("Id", 4).ValueJson("Name", "{").Build());
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
    }

    /// <summary>Checks invalid paths, text values, and write ordering fail without partial state changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonInputsPreserveAtomicityAndWriteSafeguards()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
        var insert = factory.CreateInsert().Into("PlainRow").Value("Id", 1);
        await Assert.That(() => insert.ValueJson("Name", " ")).Throws<ArgumentException>().WithParameterName("json");
        await Assert.That(insert.Build().Sql).IsEqualTo("INSERT INTO \"PlainRow\" (\"Id\") VALUES (@p0)");
        var update = factory.CreateUpdate().Table("PlainRow").SetJson("Name", "{}");
        await Assert.That(() => update.SetJsonPath("Name", "$..bad", "1")).Throws<ArgumentException>().WithParameterName("path");
        await Assert.That(() => update.SetJsonPath("Name", "$.value", null!)).Throws<ArgumentNullException>().WithParameterName("json");
        await Assert.That(() => update.SetJson("Name", "{}")).Throws<ArgumentException>().WithParameterName("column");
        await Assert.That(() => ((IUpdateReadyQueryBuilder)update).Build()).Throws<InvalidOperationException>();
        var plain = factory.CreateUpdate().Table("PlainRow").Set("Name", "{}");
        await Assert.That(() => plain.SetJsonPath("Name", "$.value", "1")).Throws<ArgumentException>();
        var select = factory.CreateSelect().Select("Id").From("PlainRow");
        await Assert.That(() => select.WhereJsonText("Name", "$.value", WhereOperator.Equal, 1)).Throws<ArgumentException>().WithParameterName("value");
        await Assert.That(() => select.WhereJsonText("Name", "$.value", WhereOperator.In, new object[] { "a", 1 })).Throws<ArgumentException>();
        await Assert.That(() => select.WhereJsonText("Name", "$.value", WhereOperator.Between, "a", 1))
            .Throws<ArgumentException>().WithParameterName("upperBound");
        await Assert.That(() => select.WhereJsonText("Name", "$..value", WhereOperator.Equal, "a")).Throws<ArgumentException>();
        await Assert.That(select.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"PlainRow\"");
        var values = new[] { "Ada", "Grace" };
        var filtered = update.WhereJsonText("Name", "$.name", WhereOperator.In, values);
        values[0] = "Changed";
        await Assert.That(filtered.Build().Parameters[1].Value).IsEqualTo("Ada");
        await Assert.That(() => update.SetJsonPath("Name", "$.value", "1")).Throws<InvalidOperationException>();
        await Assert.That(() => update.SetJson("Name", "{}")).Throws<InvalidOperationException>();
        var delete = factory.CreateDelete().From("PlainRow");
        await Assert.That(() => delete.WhereJsonText("Name", "$", WhereOperator.Equal, 1)).Throws<ArgumentException>();
        await Assert.That(() => ((IDeleteReadyQueryBuilder)delete).Build()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks JSON offsets cannot be confused with placeholder text in quoted identifiers or values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonParameterOffsetsAndNestedPredicateCacheShapesRemainCorrect()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
        var first = factory.CreateUpdate().Table("@p1").SetJsonPath("@p0", "$.name", "\"@p0 O'Brien\"")
            .WhereJsonText("@p0", "$.name", WhereOperator.Equal, "@p1").Build();
        var second = factory.CreateUpdate().Table("@p1").SetJsonPath("@p0", "$.name", "\"new\"")
            .WhereJsonText("@p0", "$.other", WhereOperator.Equal, "other").Build();
        await Assert.That(first.Sql).IsEqualTo(
            "UPDATE \"@p1\" SET \"@p0\" = jsonb_set(CAST(\"@p0\" AS JSONB), '{name}', CAST(@p0 AS JSONB), true) WHERE \"@p0\" #>> '{name}' = @p1");
        await Assert.That(second.Sql).IsEqualTo(
            "UPDATE \"@p1\" SET \"@p0\" = jsonb_set(CAST(\"@p0\" AS JSONB), '{name}', CAST(@p0 AS JSONB), true) WHERE \"@p0\" #>> '{other}' = @p1");
        await Assert.That(first.ToString()!.Contains("""CAST('"@p0 O''Brien"' AS JSONB)""")).IsTrue();
        await Assert.That(first.ToString(true)).IsEqualTo(
            """
            UPDATE "@p1"
            SET
                "@p0" = jsonb_set(CAST("@p0" AS JSONB), '{name}', CAST('"@p0 O''Brien"' AS JSONB), true)
            WHERE
                "@p0" #>> '{name}' = '@p1'
            """.ReplaceLineEndings(Environment.NewLine));
        var joined = factory.CreateSelect<PlainRow>().Select([row => row.Id])
            .Join<MappedRow>(JoinType.Inner, (row, mapped) => row.Id == mapped.Id)
            .WhereJsonText<MappedRow>(row => row.Name, "$.name", WhereOperator.Equal, "Ada")
            .Where(group => group.WhereJsonText<MappedRow>(row => row.Name, "$.active", WhereOperator.Equal, "true"))
            .Build();
        await Assert.That(joined.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"PlainRow\" AS \"t0\" INNER JOIN \"mapped\"\"rows\" AS \"t1\" ON \"t0\".\"Id\" = \"t1\".\"row_id\" "
            + "WHERE \"t1\".\"display\"\"name\" #>> '{name}' = @p0 AND (\"t1\".\"display\"\"name\" #>> '{active}' = @p1)");
    }

    private static ISqlDialect Dialect(int index) => index switch
    {
        0 => new SqliteDialect(),
        1 => new PostgreSqlDialect(),
        2 => new MySqlDialect(),
        3 => new MariaDbDialect(),
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    private static string JsonValue(int index, string parameter) => index switch
    {
        0 => $"json({parameter})",
        1 => $"CAST({parameter} AS JSONB)",
        2 => $"CAST({parameter} AS JSON)",
        3 => $"JSON_EXTRACT({parameter}, '$')",
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    private static string JsonSet(int index, string source, string path, string pgPath, string value) =>
        index == 1
            ? $"jsonb_set(CAST({source} AS JSONB), '{{{pgPath}}}', {value}, true)"
            : $"{(index == 0 ? "json_set" : "JSON_SET")}({source}, '{path}', {value})";

    private static string JsonText(int index, string column, string path, string pgPath) => index switch
    {
        0 => $"CASE json_type({column}, '{path}') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false' ELSE CAST(json_extract({column}, '{path}') AS TEXT) END",
        1 => $"{column} #>> '{{{pgPath}}}'",
        _ => $"CASE JSON_TYPE(JSON_EXTRACT({column}, '{path}')) WHEN 'NULL' THEN NULL ELSE JSON_UNQUOTE(JSON_EXTRACT({column}, '{path}')) END",
    };

    private static void SetCommand(SqliteCommand command, IBuiltQuery query)
    {
        command.CommandText = query.Sql;
        command.Parameters.Clear();
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }
    }
}
