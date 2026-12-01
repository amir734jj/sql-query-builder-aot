// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using Core.Tests.Models;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Checks saved initial stages cannot retarget configured UPDATE and DELETE statements.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SingleUseWriteTargetsRejectSavedStageReplacement()
    {
        var update = Queries.CreateUpdate();
        var configuredUpdate = update.Table("Users").Set("Name", "Ada").AllowAllRows();
        var delete = Queries.CreateDelete();
        var configuredDelete = delete.From("Users").AllowAllRows();
        await Assert.That(() => update.Table("Other")).Throws<InvalidOperationException>();
        await Assert.That(() => delete.From("Other")).Throws<InvalidOperationException>();
        await Assert.That(configuredUpdate.Build().Sql).IsEqualTo("UPDATE \"Users\" SET \"Name\" = @p0");
        await Assert.That(configuredDelete.Build().Sql).IsEqualTo("DELETE FROM \"Users\"");
    }

    /// <summary>Checks mapped and string multi-row upserts, explicit values, RETURNING, previews, and cached rebinding.</summary>
    /// <param name="cached">Whether to cache SQL shapes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UpsertsRenderAndBindAcrossDialects(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            IBuiltQuery? first = null;
            foreach (var revision in new[] { 30, 40 })
            {
                var incoming = revision == 30 ? "O'Brien @p6" : "Changed";
                var typed = factory.CreateInsert<UserRow>().Columns(row => row.Id, row => row.Name, row => row.DepartmentId)
                    .Values([new UserRow { Id = 1, Name = incoming, DepartmentId = 10 }, new UserRow { Id = 2, Name = "Grace", DepartmentId = 20 }]);
                var named = factory.CreateInsert().Into("Users").Columns("Id", "Name", "department_id")
                    .Values(1, incoming, 10).Values(2, "Grace", 20);
                var typedAction = dialect is MySqlDialect or MariaDbDialect
                    ? typed.OnDuplicateKeyUpdate()
                    : typed.OnConflict(row => row.Id).DoUpdate();
                var namedAction = dialect is MySqlDialect or MariaDbDialect
                    ? named.OnDuplicateKeyUpdate()
                    : named.OnConflict("Id").DoUpdate();
                var typedUpdate = typedAction.SetFromInserted(row => row.Name).Set(row => row.DepartmentId, revision);
                var namedUpdate = namedAction.SetFromInserted("Name").Set("department_id", revision);
                var query = dialect is MySqlDialect ? typedUpdate.Build() : typedUpdate.Returning(row => row.Id).Build();
                var namedQuery = dialect is MySqlDialect ? namedUpdate.Build() : namedUpdate.Returning("Id").Build();
                var id = dialect.QuoteIdentifier("Id");
                var name = dialect.QuoteIdentifier("Name");
                var department = dialect.QuoteIdentifier("department_id");
                var table = dialect.QuoteIdentifier("Users");
                var action = dialect is MySqlDialect or MariaDbDialect
                    ? $" ON DUPLICATE KEY UPDATE {name} = VALUES({name}), {department} = @p6"
                    : $" ON CONFLICT ({id}) DO UPDATE SET {name} = excluded.{name}, {department} = @p6";
                var returning = dialect is MySqlDialect ? string.Empty : $" RETURNING {id}";
                await Assert.That(query.Sql).IsEqualTo(
                    $"INSERT INTO {table} ({id}, {name}, {department}) VALUES (@p0, @p1, @p2), (@p3, @p4, @p5)" + action + returning);
                await Assert.That(namedQuery.Sql).IsEqualTo(query.Sql);
                await Assert.That(query.Parameters.Count).IsEqualTo(7);
                await Assert.That(query.Parameters[1].Value).IsEqualTo(incoming);
                await Assert.That(query.Parameters[6].Name).IsEqualTo("@p6");
                await Assert.That(query.Parameters[6].Value).IsEqualTo(revision);
                await Assert.That(query.ToString(formatted: false, inlineParameters: true)).IsEqualTo(
                    $"INSERT INTO {table} ({id}, {name}, {department}) VALUES (1, '{incoming.Replace("'", "''")}', 10), (2, 'Grace', 20)"
                    + action.Replace("@p6", revision.ToString()) + returning);
                if (first is not null)
                {
                    await Assert.That(first.Parameters[1].Value).IsEqualTo("O'Brien @p6");
                    await Assert.That(first.Parameters[6].Value).IsEqualTo(30);
                    if (cached)
                    {
                        await Assert.That(ReferenceEquals(first.Sql, query.Sql)).IsTrue();
                    }
                }

                first = query;
            }
        }
    }

    /// <summary>Checks single/multi-row upserts update only conflicts and return actual SQLite results.</summary>
    /// <param name="typed">Whether to use mapped properties.</param>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SqliteUpsertsExecuteInsertedAndExplicitValues(bool typed, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Users (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL UNIQUE, department_id INTEGER); INSERT INTO Users VALUES (1, 'Original', 5)";
        command.ExecuteNonQuery();
        var query = typed
            ? factory.CreateInsert<UserRow>().Columns(row => row.Id, row => row.Name, row => row.DepartmentId)
                .Values([new UserRow { Id = 1, Name = "Updated", DepartmentId = 10 }, new UserRow { Id = 2, Name = "Inserted", DepartmentId = 20 }])
                .OnConflict(row => row.Id).DoUpdate().SetFromInserted(row => row.Name).Set(row => row.DepartmentId, 99)
                .Returning(row => row.Id, row => row.Name, row => row.DepartmentId).Build()
            : factory.CreateInsert().Into("Users").Columns("Id", "Name", "department_id").Values(1, "Updated", 10).Values(2, "Inserted", 20)
                .OnConflict("Id").DoUpdate().SetFromInserted("Name").Set("department_id", 99).Returning("Id", "Name", "department_id").Build();
        SetQuery(command, query);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add($"{reader.GetInt32(0)}:{reader.GetString(1)}:{reader.GetInt32(2)}");
            }

            rows.Sort(StringComparer.Ordinal);
            await Assert.That(string.Join(",", rows)).IsEqualTo("1:Updated:99,2:Inserted:20");
        }

        var explicitOnly = typed
            ? factory.CreateInsert<UserRow>().Value(row => row.Id, 1).Value(row => row.Name, "Ignored")
                .OnConflict(row => row.Id).DoUpdate().Set(row => row.DepartmentId, 42).Returning(row => row.Name).Build()
            : factory.CreateInsert().Into("Users").Value("Id", 1).Value("Name", "Ignored")
                .OnConflict("Id").DoUpdate().Set("department_id", 42).Returning("Name").Build();
        SetQuery(command, explicitOnly);
        await Assert.That(command.ExecuteScalar()).IsEqualTo("Updated");
        command.CommandText = "SELECT department_id FROM Users WHERE Id = 1";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(42);
        var nothing = typed
            ? factory.CreateInsert<UserRow>().Value(row => row.Id, 1).Value(row => row.Name, "NotWritten")
                .OnConflict(row => row.Id).DoNothing().Returning(row => row.Id).Build()
            : factory.CreateInsert().Into("Users").Value("Id", 1).Value("Name", "NotWritten")
                .OnConflict("Id").DoNothing().Returning("Id").Build();
        SetQuery(command, nothing);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsFalse();
        }

        var anyConflict = factory.CreateInsert().Into("Users").Value("Id", 3).Value("Name", "Updated")
            .OnConflict().DoNothing().Build();
        SetQuery(command, anyConflict);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(0);
        var notNull = factory.CreateInsert().Into("Users").Value("Id", 4).Value("Name", null)
            .OnConflict().DoNothing().Build();
        SetQuery(command, notNull);
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        var wrongTarget = factory.CreateInsert().Into("Users").Value("Id", 3).Value("Name", "Updated")
            .OnConflict("Id").DoNothing().Build();
        SetQuery(command, wrongTarget);
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
    }

    /// <summary>Checks incoming values are not shadowed by a table named excluded.</summary>
    /// <param name="table">The target table name.</param>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("excluded", false)]
    [Arguments("excluded", true)]
    [Arguments("EXCLUDED", false)]
    [Arguments("EXCLUDED", true)]
    public async Task SqliteUpsertsHandleExcludedTableNames(string table, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE TABLE \"{table}\" (Id INTEGER PRIMARY KEY, Name TEXT); INSERT INTO \"{table}\" VALUES (1, 'Original')";
        command.ExecuteNonQuery();
        foreach (var name in new[] { "Updated", "Rebound" })
        {
            var query = factory.CreateInsert().Into(table).Value("Id", 1).Value("Name", name)
                .OnConflict("Id").DoUpdate().SetFromInserted("Name").Returning("Name").Build();
            SetQuery(command, query);
            await Assert.That(command.ExecuteScalar()).IsEqualTo(name);
        }
    }

    /// <summary>Checks conflict actions and assignment kinds have distinct cached SQL shapes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpsertCacheShapesDistinguishActionsTargetsAndAssignments()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var plain = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada").Build();
        var nothing = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada").OnConflict("Id").DoNothing().Build();
        var any = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada").OnConflict().DoNothing().Build();
        var other = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada").OnConflict("Name").DoNothing().Build();
        var incoming = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada")
            .OnConflict("Id").DoUpdate().SetFromInserted("Name").Build();
        var explicitValue = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada")
            .OnConflict("Id").DoUpdate().Set("Name", null).Build();
        await Assert.That(new[] { plain.Sql, nothing.Sql, any.Sql, other.Sql, incoming.Sql, explicitValue.Sql }.Distinct().Count()).IsEqualTo(6);
        await Assert.That(explicitValue.Parameters[2].Value).IsEqualTo(DBNull.Value);
        var again = factory.CreateInsert().Into("Rows").Value("Id", 2).Value("Name", "Grace")
            .OnConflict("Id").DoUpdate().Set("Name", "Changed").Build();
        await Assert.That(ReferenceEquals(explicitValue.Sql, again.Sql)).IsTrue();
        await Assert.That(again.Parameters[2].Value).IsEqualTo("Changed");
        var firstOrder = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada")
            .OnConflict("Id").DoUpdate().Set("Name", "Changed").Set("Other", 7).Build();
        var reversed = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada")
            .OnConflict("Id").DoUpdate().Set("Other", 8).Set("Name", "Different").Build();
        await Assert.That(firstOrder.Sql.EndsWith("\"Name\" = @p2, \"Other\" = @p3", StringComparison.Ordinal)).IsTrue();
        await Assert.That(reversed.Sql.EndsWith("\"Other\" = @p2, \"Name\" = @p3", StringComparison.Ordinal)).IsTrue();
        await Assert.That(reversed.Parameters[2].Value).IsEqualTo(8);
        await Assert.That(reversed.Parameters[3].Value).IsEqualTo("Different");
        var excluded = factory.CreateInsert().Into("excluded").Value("Id", 1).Value("Name", "Ada")
            .OnConflict("Id").DoUpdate().SetFromInserted("Name").Build();
        await Assert.That(excluded.Sql).IsEqualTo(
            "INSERT INTO \"excluded\" AS \"upsert_target\" (\"Id\", \"Name\") VALUES (@p0, @p1) ON CONFLICT (\"Id\") DO UPDATE SET \"Name\" = excluded.\"Name\"");
    }

    /// <summary>Checks dialect guards, incomplete actions, duplicates, and retained builder references.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpsertValidationIsAtomicAndPreservesInsertStages()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var insert = factory.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada");
        var plain = insert.Build();
        await Assert.That(() => insert.OnConflict("Id", "id")).Throws<ArgumentException>();
        await Assert.That(() => insert.OnConflict(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => insert.OnDuplicateKeyUpdate()).Throws<NotSupportedException>();
        await Assert.That(insert.Build().Sql).IsEqualTo(plain.Sql);
        var target = new[] { "Id" };
        var conflict = insert.OnConflict(target);
        target[0] = "Changed";
        await Assert.That(() => insert.Build()).Throws<InvalidOperationException>();
        await Assert.That(() => insert.Value("Other", 2)).Throws<InvalidOperationException>();
        await Assert.That(() => insert.OnConflict("Id")).Throws<InvalidOperationException>();
        var update = conflict.DoUpdate();
        await Assert.That(() => insert.Build()).Throws<InvalidOperationException>();
        await Assert.That(() => update.SetFromInserted("Name", "Missing")).Throws<ArgumentException>();
        await Assert.That(() => update.SetFromInserted()).Throws<ArgumentException>();
        await Assert.That(() => update.Set(" ", 1)).Throws<ArgumentException>();
        var ready = update.SetFromInserted("name");
        var snapshot = ready.Build();
        await Assert.That(snapshot.Sql).IsEqualTo(
            "INSERT INTO \"Rows\" (\"Id\", \"Name\") VALUES (@p0, @p1) ON CONFLICT (\"Id\") DO UPDATE SET \"Name\" = excluded.\"Name\"");
        await Assert.That(() => ready.Set("NAME", "Changed")).Throws<ArgumentException>();
        await Assert.That(() => ready.SetFromInserted("Id", "Name")).Throws<ArgumentException>();
        await Assert.That(ready.Build().Sql).IsEqualTo(snapshot.Sql);
        ready.Set("Other", null).Returning("Id");
        await Assert.That(() => ready.Set("Another", 3)).Throws<InvalidOperationException>();
        await Assert.That(snapshot.Parameters.Count).IsEqualTo(2);
        var empty = factory.CreateInsert().Into("Rows").Value("Id", 1).OnConflict();
        await Assert.That(() => empty.DoUpdate()).Throws<InvalidOperationException>();
        await Assert.That(empty.DoNothing().Build().Sql.EndsWith("ON CONFLICT DO NOTHING", StringComparison.Ordinal)).IsTrue();
        var multi = factory.CreateInsert().Into("Rows").Columns("Id").Values(1);
        multi.OnConflict("Id").DoNothing();
        await Assert.That(() => multi.Values(2)).Throws<InvalidOperationException>();
        var typed = factory.CreateInsert<MappedRow>().Value(row => row.Id, 1).Value(row => row.Name, "Ada");
        await Assert.That(() => typed.OnConflict(row => row.Ignored)).Throws<ArgumentException>();
        var typedUpdate = typed.OnConflict(row => row.Id).DoUpdate();
        await Assert.That(() => typedUpdate.Set(row => row.Ignored, "Ignored")).Throws<ArgumentException>();
        await Assert.That(() => typedUpdate.SetFromInserted(row => row.Name, row => row.Ignored)).Throws<ArgumentException>();
        await Assert.That(typedUpdate.SetFromInserted(row => row.Name).Build().Sql).IsEqualTo(
            "INSERT INTO \"mapped\"\"rows\" (\"row_id\", \"display\"\"name\") VALUES (@p0, @p1) ON CONFLICT (\"row_id\") DO UPDATE SET \"display\"\"name\" = excluded.\"display\"\"name\"");
        foreach (var dialect in new ISqlDialect[] { new MySqlDialect(), new MariaDbDialect() })
        {
            var mysql = new SqlQueryBuilder(dialect)
                .CreateInsert().Into("Rows").Value("Id", 1);
            await Assert.That(() => mysql.OnConflict("Id")).Throws<NotSupportedException>();
            var mysqlUpdate = mysql.OnDuplicateKeyUpdate();
            await Assert.That(() => mysql.Build()).Throws<InvalidOperationException>();
            var complete = mysqlUpdate.Set("Other", "Changed");
            await Assert.That(() => complete.Set("OTHER", "Duplicate")).Throws<ArgumentException>();
            if (dialect is MySqlDialect)
            {
                await Assert.That(() => complete.Returning("Id").Build()).Throws<NotSupportedException>();
            }
        }

        var postgres = new SqlQueryBuilder(new PostgreSqlDialect())
            .CreateInsert().Into("Rows").Value("Name", "Ada").Value("name", "Grace")
            .OnConflict("Name", "name").DoUpdate().SetFromInserted("Name", "name").Build();
        await Assert.That(postgres.Sql.EndsWith("\"Name\" = excluded.\"Name\", \"name\" = excluded.\"name\"", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks upsert debug previews format conflict clauses and VALUES column references.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpsertPreviewsFormatConflictClauses()
    {
        var sqlite = Queries.CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada")
            .OnConflict("Id").DoUpdate().SetFromInserted("Name").Set("Other", "Changed").Build();
        await Assert.That(sqlite.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            INSERT INTO "Rows" ("Id", "Name")
            VALUES
                (1, 'Ada')
            ON CONFLICT ("Id") DO UPDATE SET
                "Name" = excluded."Name",
                "Other" = 'Changed'
            """.ReplaceLineEndings(Environment.NewLine));
        var mysql = new SqlQueryBuilder(new MySqlDialect())
            .CreateInsert().Into("Rows").Value("Id", 1).Value("Name", "Ada")
            .OnDuplicateKeyUpdate().SetFromInserted("Name").Set("Other", "Changed").Build();
        await Assert.That(mysql.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            INSERT INTO `Rows` (`Id`, `Name`)
            VALUES
                (1, 'Ada')
            ON DUPLICATE KEY UPDATE
                `Name` = VALUES(`Name`),
                `Other` = 'Changed'
            """.ReplaceLineEndings(Environment.NewLine));
    }

    /// <summary>Checks SQLite's ASCII-only case folding does not merge distinct Unicode columns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SqliteWritesPreserveDistinctUnicodeColumns()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var insert = factory.CreateInsert().Into("Rows").Columns("\u00C4", "\u00E4").Values(1, 2).Build();
        var update = factory.CreateUpdate().Table("Rows").Set("\u00C4", 3).Set("\u00E4", 4).AllowAllRows().Build();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Rows (\"\u00C4\" INTEGER, \"\u00E4\" INTEGER)";
        command.ExecuteNonQuery();
        SetQuery(command, insert);
        command.ExecuteNonQuery();
        SetQuery(command, update);
        command.ExecuteNonQuery();
        command.CommandText = "SELECT \"\u00C4\", \"\u00E4\" FROM Rows";
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(3);
        await Assert.That(reader.GetInt32(1)).IsEqualTo(4);
    }

    /// <summary>Checks duplicate writes respect column-name case rules without partially changing builders.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CaseOnlyDuplicateWriteColumnsRespectDialect(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            var insert = factory.CreateInsert().Into("Users").Value("Name", "first");
            var columns = factory.CreateInsert().Into("Users").Columns("Name");
            var update = factory.CreateUpdate().Table("Users").Set("Name", "first");
            if (dialect is PostgreSqlDialect)
            {
                insert.Value("name", "second");
                columns.Columns("name");
                update.Set("name", "second");
                await Assert.That(insert.Build().Sql).IsEqualTo("INSERT INTO \"Users\" (\"Name\", \"name\") VALUES (@p0, @p1)");
                await Assert.That(columns.Values("first", "second").Build().Sql).IsEqualTo(insert.Build().Sql);
                await Assert.That(update.AllowAllRows().Build().Sql).IsEqualTo("UPDATE \"Users\" SET \"Name\" = @p0, \"name\" = @p1");
            }
            else
            {
                await Assert.That(() => insert.Value("name", "second")).Throws<ArgumentException>();
                await Assert.That(() => columns.Columns("Other", "name")).Throws<ArgumentException>();
                await Assert.That(() => factory.CreateInsert().Into("Users").Columns("Name", "name")).Throws<ArgumentException>();
                await Assert.That(() => update.Set("name", "second")).Throws<ArgumentException>();
                await Assert.That(() => update.SetJsonPath("name", "$.value", "1")).Throws<ArgumentException>();
                var name = dialect.QuoteIdentifier("Name");
                var table = dialect.QuoteIdentifier("Users");
                await Assert.That(insert.Build().Sql).IsEqualTo($"INSERT INTO {table} ({name}) VALUES (@p0)");
                await Assert.That(columns.Values("first").Build().Sql).IsEqualTo(insert.Build().Sql);
                var query = update.AllowAllRows().Build();
                await Assert.That(query.Sql).IsEqualTo($"UPDATE {table} SET {name} = @p0");
                await Assert.That(query.Parameters[0].Value).IsEqualTo("first");
            }
        }
    }

    /// <summary>Checks returning lists and their order distinguish cached SQL while values stay per-query.</summary>
    /// <param name="update">Whether to build UPDATE instead of DELETE.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteReturningListsHaveDistinctCacheShapes(bool update)
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        IBuiltQuery plain;
        IBuiltQuery idOnly;
        IBuiltQuery both;
        IBuiltQuery reversed;
        IBuiltQuery repeated;
        if (update)
        {
            var builder = factory.CreateUpdate().Table("Users").Set("Name", "Changed")
                .Where("Id", WhereOperator.Equal, 1);
            plain = builder.Build();
            idOnly = builder.Returning("Id").Build();
            both = builder.Returning("Name").Build();
            reversed = factory.CreateUpdate().Table("Users").Set("Name", "Other")
                .Where("Id", WhereOperator.Equal, 2).Returning("Name", "Id").Build();
            repeated = factory.CreateUpdate().Table("Users").Set("Name", "Again")
                .Where("Id", WhereOperator.Equal, 3).Returning("Id", "Name").Build();
        }
        else
        {
            var builder = factory.CreateDelete().From("Users").Where("Id", WhereOperator.Equal, 1);
            plain = builder.Build();
            idOnly = builder.Returning("Id").Build();
            both = builder.Returning("Name").Build();
            reversed = factory.CreateDelete().From("Users").Where("Id", WhereOperator.Equal, 2)
                .Returning("Name", "Id").Build();
            repeated = factory.CreateDelete().From("Users").Where("Id", WhereOperator.Equal, 3)
                .Returning("Id", "Name").Build();
        }

        await Assert.That(idOnly.Sql).IsEqualTo(plain.Sql + " RETURNING \"Id\"");
        await Assert.That(both.Sql).IsEqualTo(plain.Sql + " RETURNING \"Id\", \"Name\"");
        await Assert.That(reversed.Sql).IsEqualTo(plain.Sql + " RETURNING \"Name\", \"Id\"");
        await Assert.That(repeated.Sql).IsEqualTo(both.Sql);
        await Assert.That(ReferenceEquals(repeated.Sql, both.Sql)).IsTrue();
        await Assert.That(both.Parameters[both.Parameters.Count - 1].Value).IsEqualTo(1);
        await Assert.That(reversed.Parameters[reversed.Parameters.Count - 1].Value).IsEqualTo(2);
        await Assert.That(repeated.Parameters[repeated.Parameters.Count - 1].Value).IsEqualTo(3);
    }

    /// <summary>Checks returned updated and deleted values, mapped identifiers, snapshots, and cache hits.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <param name="cached">Whether to reuse SQL through a cache.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task UpdateAndDeleteReturningExecuteMappedRows(bool typed, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = CreateMappedWriteDatabase();
        await using var command = connection.CreateCommand();
        foreach (var id in new[] { 7, 9 })
        {
            IBuiltQuery update;
            IBuiltQuery snapshot;
            IBuiltQuery delete;
            if (typed)
            {
                var updating = factory.CreateUpdate<MappedRow>().Set(row => row.Name, $"Changed {id}")
                    .Where(group => group.Where(row => row.Id, WhereOperator.Equal, id));
                snapshot = updating.Build();
                update = updating.Returning(row => row.Id).Returning(row => row.Name).Build();
                delete = factory.CreateDelete<MappedRow>().Where(row => row.Id, WhereOperator.Equal, id)
                    .Returning(row => row.Id, row => row.Name).Build();
            }
            else
            {
                var updating = factory.CreateUpdate().Table("mapped\"rows").Set("display\"name", $"Changed {id}")
                    .Where(group => group.Where("row_id", WhereOperator.Equal, id));
                snapshot = updating.Build();
                update = updating.Returning("row_id").Returning("display\"name").Build();
                delete = factory.CreateDelete().From("mapped\"rows").Where("row_id", WhereOperator.Equal, id)
                    .Returning("row_id", "display\"name").Build();
            }

            await Assert.That(snapshot.Sql).IsEqualTo(
                "UPDATE \"mapped\"\"rows\" SET \"display\"\"name\" = @p0 WHERE (\"row_id\" = @p1)");
            await Assert.That(update.Sql).IsEqualTo(
                snapshot.Sql + " RETURNING \"row_id\", \"display\"\"name\"");
            await Assert.That(delete.Sql).IsEqualTo(
                "DELETE FROM \"mapped\"\"rows\" WHERE \"row_id\" = @p0 RETURNING \"row_id\", \"display\"\"name\"");
            await Assert.That(update.Parameters.Count).IsEqualTo(2);
            await Assert.That(update.Parameters[0].Value).IsEqualTo($"Changed {id}");
            await Assert.That(update.Parameters[1].Value).IsEqualTo(id);
            await Assert.That(delete.Parameters.Count).IsEqualTo(1);
            await Assert.That(delete.Parameters[0].Value).IsEqualTo(id);
            await Assert.That(update.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
                $"""
                UPDATE "mapped""rows"
                SET
                    "display""name" = 'Changed {id}'
                WHERE
                    (
                        "row_id" = {id}
                    )
                RETURNING
                    "row_id",
                    "display""name"
                """.ReplaceLineEndings(Environment.NewLine));
            foreach (var query in new[] { update, delete })
            {
                SetQuery(command, query);
                await using var reader = await command.ExecuteReaderAsync();
                await Assert.That(reader.Read()).IsTrue();
                await Assert.That(reader.GetInt32(0)).IsEqualTo(id);
                await Assert.That(reader.GetString(1)).IsEqualTo($"Changed {id}");
                await Assert.That(reader.Read()).IsFalse();
            }

            SetQuery(command, delete);
            await using var empty = await command.ExecuteReaderAsync();
            await Assert.That(empty.Read()).IsFalse();
        }

        command.CommandText = "SELECT row_id FROM \"mapped\"\"rows\"";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(8);
    }

    /// <summary>Checks returning-column validation is atomic and does not bypass write safeguards.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteReturningValidatesColumnsAndPreservesSafety()
    {
        var update = Queries.CreateUpdate<MappedRow>().Set(row => row.Name, "Changed")
            .Where(row => row.Id, WhereOperator.Equal, 7).Returning(row => row.Id);
        var delete = Queries.CreateDelete<MappedRow>().Where(row => row.Id, WhereOperator.Equal, 7)
            .Returning(row => row.Id);
        var snapshot = update.Build();
        await Assert.That(() => update.Returning(row => row.Name, row => row.Id)).Throws<ArgumentException>();
        await Assert.That(() => delete.Returning(row => row.Name, row => row.Id)).Throws<ArgumentException>();
        await Assert.That(() => update.Returning(row => row.Name, row => row.Ignored)).Throws<ArgumentException>();
        await Assert.That(() => delete.Returning(row => row.Name, row => row.Ignored)).Throws<ArgumentException>();
        await Assert.That(() => update.Returning()).Throws<ArgumentException>();
        await Assert.That(() => delete.Returning(null!)).Throws<ArgumentNullException>();
        await Assert.That(update.Build().Sql).IsEqualTo(snapshot.Sql);
        await Assert.That(delete.Build().Sql).IsEqualTo(
            "DELETE FROM \"mapped\"\"rows\" WHERE \"row_id\" = @p0 RETURNING \"row_id\"");
        await Assert.That(update.Returning(row => row.Name).Build().Sql).IsEqualTo(
            snapshot.Sql + ", \"display\"\"name\"");

        var namedUpdate = Queries.CreateUpdate().Table("Users").Set("Name", "Changed")
            .Where("Id", WhereOperator.Equal, 1).Returning("Id");
        var namedDelete = Queries.CreateDelete().From("Users").Where("Id", WhereOperator.Equal, 1).Returning("Id");
        foreach (var invalid in new[] { new[] { "Name", "Id" }, new[] { "Name", " " }, new string[] { null! }, Array.Empty<string>() })
        {
            await Assert.That(() => namedUpdate.Returning(invalid)).Throws<ArgumentException>();
            await Assert.That(() => namedDelete.Returning(invalid)).Throws<ArgumentException>();
        }

        await Assert.That(namedUpdate.Build().Sql).IsEqualTo(
            "UPDATE \"Users\" SET \"Name\" = @p0 WHERE \"Id\" = @p1 RETURNING \"Id\"");
        await Assert.That(namedDelete.Build().Sql).IsEqualTo(
            "DELETE FROM \"Users\" WHERE \"Id\" = @p0 RETURNING \"Id\"");
        await Assert.That(typeof(IUpdateAssignmentsQueryBuilder<MappedRow>).GetMethod("Returning")).IsNull();
        await Assert.That(typeof(IDeleteQueryBuilder<MappedRow>).GetMethod("Returning")).IsNull();
        await Assert.That(() => ((IUpdateReadyQueryBuilder<MappedRow>)Queries.CreateUpdate<MappedRow>()
            .Set(row => row.Name, "Changed")).Returning(row => row.Id)).Throws<InvalidOperationException>();
        await Assert.That(() => ((IDeleteReadyQueryBuilder<MappedRow>)Queries.CreateDelete<MappedRow>())
            .Returning(row => row.Id)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks explicit all-row writes can return multiple rows without a WHERE clause.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AllRowWritesCanReturnMultipleRows(bool typed)
    {
        var update = typed
            ? Queries.CreateUpdate<PlainRow>().Set(row => row.Name, "Changed").AllowAllRows()
                .Returning(row => row.Id, row => row.Name).Build()
            : Queries.CreateUpdate().Table("PlainRow").Set("Name", "Changed").AllowAllRows()
                .Returning("Id", "Name").Build();
        var delete = typed
            ? Queries.CreateDelete<PlainRow>().AllowAllRows().Returning(row => row.Id, row => row.Name).Build()
            : Queries.CreateDelete().From("PlainRow").AllowAllRows().Returning("Id", "Name").Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER, Name TEXT); INSERT INTO PlainRow VALUES (1, 'Ada'), (2, 'Grace')";
        command.ExecuteNonQuery();
        foreach (var query in new[] { update, delete })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
                await Assert.That(reader.GetString(1)).IsEqualTo("Changed");
            }

            ids.Sort();
            await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
        }

        command.CommandText = "SELECT COUNT(*) FROM PlainRow";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(0);
    }

    /// <summary>Checks database-null write filters preserve assignments and affect only matching rows.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DatabaseNullWriteFiltersExecuteWithContiguousParameters(bool typed)
    {
        var update = typed
            ? Queries.CreateUpdate<NullableUserRow>().Set(user => user.DepartmentId, 20)
                .Where(group => group.Where(user => user.DepartmentId, WhereOperator.Equal, DBNull.Value)
                    .AndWhere(user => user.Id, WhereOperator.GreaterThan, 2)).Build()
            : Queries.CreateUpdate().Table("Users").Set("department_id", 20)
                .Where(group => group.Where("department_id", WhereOperator.Equal, DBNull.Value)
                    .AndWhere("Id", WhereOperator.GreaterThan, 2)).Build();
        var delete = typed
            ? Queries.CreateDelete<NullableUserRow>()
                .Where(group => group.Where(user => user.DepartmentId, WhereOperator.NotEqual, DBNull.Value)
                    .AndWhere(user => user.Id, WhereOperator.GreaterThan, 2)).Build()
            : Queries.CreateDelete().From("Users")
                .Where(group => group.Where("department_id", WhereOperator.NotEqual, DBNull.Value)
                    .AndWhere("Id", WhereOperator.GreaterThan, 2)).Build();
        await Assert.That(update.Sql).IsEqualTo(
            "UPDATE \"Users\" SET \"department_id\" = @p0 WHERE (\"department_id\" IS NULL AND \"Id\" > @p1)");
        await Assert.That(delete.Sql).IsEqualTo(
            "DELETE FROM \"Users\" WHERE (\"department_id\" IS NOT NULL AND \"Id\" > @p0)");
        await Assert.That(update.Parameters.Count).IsEqualTo(2);
        await Assert.That(update.Parameters[0].Value).IsEqualTo(20);
        await Assert.That(update.Parameters[1].Value).IsEqualTo(2);
        await Assert.That(delete.Parameters.Count).IsEqualTo(1);
        await Assert.That(delete.Parameters[0].Value).IsEqualTo(2);

        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'NullKey')";
        command.ExecuteNonQuery();
        SetQuery(command, delete);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(0);
        SetQuery(command, update);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT department_id FROM Users WHERE Id = 3";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(20);
        SetQuery(command, delete);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT COUNT(*) FROM Users";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(2);
    }

    /// <summary>Gets or sets the WritesCombineGroupedFiltersAndOrPredicates value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesCombineGroupedFiltersAndOrPredicates(bool typed)
    {
        var update = typed
            ? Queries.CreateUpdate<UserRow>().Set(user => user.Name, "Matched")
                .Where(group => group.Where(user => user.Id, WhereOperator.Equal, 1))
                .OrWhere(user => user.Id, WhereOperator.Equal, 2)
                .OrWhere(group => group.Where(user => user.Id, WhereOperator.Equal, 3)).Build()
            : Queries.CreateUpdate().Table("Users").Set("Name", "Matched")
                .Where(group => group.Where("Id", WhereOperator.Equal, 1))
                .OrWhere("Id", WhereOperator.Equal, 2)
                .OrWhere(group => group.Where("Id", WhereOperator.Equal, 3)).Build();
        var delete = typed
            ? Queries.CreateDelete<UserRow>()
                .Where(group => group.Where(user => user.Id, WhereOperator.Equal, 1))
                .OrWhere(user => user.Id, WhereOperator.Equal, 2).Build()
            : Queries.CreateDelete().From("Users")
                .Where(group => group.Where("Id", WhereOperator.Equal, 1))
                .OrWhere("Id", WhereOperator.Equal, 2).Build();
        await Assert.That(update.Sql).IsEqualTo(
            "UPDATE \"Users\" SET \"Name\" = @p0 WHERE (\"Id\" = @p1) OR \"Id\" = @p2 OR (\"Id\" = @p3)");
        await Assert.That(delete.Sql).IsEqualTo("DELETE FROM \"Users\" WHERE (\"Id\" = @p0) OR \"Id\" = @p1");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, update);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        SetQuery(command, delete);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
    }

    /// <summary>Gets or sets the RetainedInsertStagesRejectIncompatibleChanges value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task RetainedInsertStagesRejectIncompatibleChanges()
    {
        var target = Queries.CreateInsert();
        var selected = target.Into("Users");
        await Assert.That(() => selected.Columns()).Throws<ArgumentException>();
        await Assert.That(() => ((IInsertColumnsQueryBuilder)selected).Values(1)).Throws<InvalidOperationException>();
        await Assert.That(() => target.Into("Other")).Throws<InvalidOperationException>();
        var single = selected.Value("Id", 1);
        await Assert.That(() => selected.Columns("Name")).Throws<InvalidOperationException>();
        await Assert.That(() => ((IInsertColumnsQueryBuilder)single).Values(2)).Throws<InvalidOperationException>();
        await Assert.That(single.Build().Sql).IsEqualTo("INSERT INTO \"Users\" (\"Id\") VALUES (@p0)");
    }

    /// <summary>Gets or sets the WriteStagesRequireTheNecessarySteps value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task WriteStagesRequireTheNecessarySteps()
    {
        await Assert.That(typeof(IInsertQueryBuilder).GetMethod("Build")).IsNull();
        await Assert.That(typeof(IInsertTargetQueryBuilder).GetMethod("Values")).IsNull();
        await Assert.That(typeof(IInsertColumnsQueryBuilder).GetMethod("Build")).IsNull();
        await Assert.That(typeof(IMultiRowInsertQueryBuilder).GetMethod("Columns")).IsNull();
        await Assert.That(typeof(IInsertReturningQueryBuilder).GetMethod("Values")).IsNull();
        await Assert.That(typeof(IInsertQueryBuilder<PlainRow>).GetMethod("Build")).IsNull();
        await Assert.That(typeof(IInsertColumnsQueryBuilder<PlainRow>).GetMethod("Build")).IsNull();
        await Assert.That(typeof(IUpdateQueryBuilder<UserRow>).GetMethod("Build")).IsNull();
        await Assert.That(typeof(IUpdateAssignmentsQueryBuilder<UserRow>).GetMethod("Build")).IsNull();
        await Assert.That(typeof(IUpdateReadyQueryBuilder<UserRow>).GetMethod("Set")).IsNull();
        await Assert.That(typeof(IDeleteQueryBuilder<UserRow>).GetMethod("Build")).IsNull();
        await Assert.That(typeof(ICreateTableColumnsQueryBuilder).GetMethod("Build")).IsNull();
    }

    /// <summary>Gets or sets the RetainedInsertStagesCannotChangeEarlierClauses value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task RetainedInsertStagesCannotChangeEarlierClauses()
    {
        var columns = Queries.CreateInsert().Into("Users").Columns("Id");
        var rows = columns.Values(1);
        await Assert.That(() => columns.Columns("Name")).Throws<InvalidOperationException>();
        var returning = rows.Returning("Id");
        await Assert.That(() => rows.Values(2)).Throws<InvalidOperationException>();
        await Assert.That(returning.Build().Sql)
            .IsEqualTo("INSERT INTO \"Users\" (\"Id\") VALUES (@p0) RETURNING \"Id\"");

        var single = Queries.CreateInsert<UserRow>().Value(user => user.Id, 1);
        var typedReturning = single.Returning(user => user.Id);
        await Assert.That(() => single.Value(user => user.Name, "Ada")).Throws<InvalidOperationException>();
        await Assert.That(typedReturning.Build().Parameters.Count).IsEqualTo(1);
    }

    /// <summary>Gets or sets the RetainedUpdateStageCannotAddAssignmentsAfterFilter value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task RetainedUpdateStageCannotAddAssignmentsAfterFilter()
    {
        var assignments = Queries.CreateUpdate<UserRow>().Set(user => user.Name, "Ada");
        var filtered = assignments.Where(user => user.Id, WhereOperator.Equal, 1);
        await Assert.That(() => assignments.Set(user => user.Id, 2)).Throws<InvalidOperationException>();
        await Assert.That(filtered.Build().Sql)
            .IsEqualTo("UPDATE \"Users\" SET \"Name\" = @p0 WHERE \"Id\" = @p1");
    }

    /// <summary>Gets or sets the StringInsertStagesSupportSettingTableAndReturningRows value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StringInsertStagesSupportSettingTableAndReturningRows()
    {
        var single = Queries.CreateInsert()
            .Into("PlainRow")
            .Value("Name", "Ada")
            .Returning("Id", "Name")
            .Build();
        var multiple = Queries.CreateInsert()
            .Into("PlainRow")
            .Columns("Name")
            .Values("Grace")
            .Values("Alan")
            .Returning("Id", "Name")
            .Build();

        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER PRIMARY KEY, Name TEXT)";
        command.ExecuteNonQuery();

        SetQuery(command, single);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
            await Assert.That(reader.GetString(1)).IsEqualTo("Ada");
            await Assert.That(reader.Read()).IsFalse();
        }

        SetQuery(command, multiple);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
            await Assert.That(reader.GetString(1)).IsEqualTo("Grace");
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(3);
            await Assert.That(reader.GetString(1)).IsEqualTo("Alan");
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    /// <summary>Gets or sets the InsertReturningReadsGeneratedIdsAndValues value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InsertReturningReadsGeneratedIdsAndValues(bool typed)
    {
        var query = typed
            ? Queries.CreateInsert<PlainRow>().Value(row => row.Name, "Ada' @p0")
                .Returning(row => row.Id, row => row.Name).Build()
            : Queries.CreateInsert().Into("PlainRow").Value("Name", "Ada' @p0")
                .Returning("Id", "Name").Build();

        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"PlainRow\" (\"Name\") VALUES (@p0) RETURNING \"Id\", \"Name\"");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            INSERT INTO "PlainRow" ("Name")
            VALUES
                ('Ada'' @p0')
            RETURNING
                "Id",
                "Name"
            """.ReplaceLineEndings(Environment.NewLine));
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER PRIMARY KEY, Name TEXT)";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        for (var id = 1; id <= 2; id++)
        {
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(id);
            await Assert.That(reader.GetString(1)).IsEqualTo("Ada' @p0");
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    /// <summary>Gets or sets the MultiRowInsertReturningUsesMappedColumnsAndValidatesAtomically value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MultiRowInsertReturningUsesMappedColumnsAndValidatesAtomically()
    {
        var builder = Queries.CreateInsert<MappedRow>()
            .Columns(row => row.Id, row => row.Name)
            .Values([new MappedRow { Id = 10, Name = "Ada" }, new MappedRow { Id = 11, Name = "Grace" }])
            .Returning(row => row.Id);
        var snapshot = builder.Build();
        await Assert.That(() => builder.Returning(row => row.Name, row => row.Id)).Throws<ArgumentException>();
        await Assert.That(() => builder.Returning(row => row.Ignored)).Throws<ArgumentException>();
        await Assert.That(() => builder.Returning()).Throws<ArgumentException>();
        builder.Returning(row => row.Name);
        var query = builder.Build();
        await Assert.That(snapshot.Sql.EndsWith(" RETURNING \"row_id\"")).IsTrue();
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"mapped\"\"rows\" (\"row_id\", \"display\"\"name\") VALUES (@p0, @p1), (@p2, @p3) RETURNING \"row_id\", \"display\"\"name\"");
        await using var connection = CreateMappedWriteDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(10);
        await Assert.That(reader.GetString(1)).IsEqualTo("Ada");
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(11);
        await Assert.That(reader.GetString(1)).IsEqualTo("Grace");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the InsertValuesPairColumnsWithValues value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InsertValuesPairColumnsWithValues(bool typed)
    {
        var query = typed
            ? Queries.CreateInsert<MappedRow>()
                .Value(row => row.Id, 10).Value(row => row.Name, "Ada' @p1").Build()
            : Queries.CreateInsert().Into("mapped\"rows")
                .Value("row_id", 10).Value("display\"name", "Ada' @p1").Build();

        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"mapped\"\"rows\" (\"row_id\", \"display\"\"name\") VALUES (@p0, @p1)");
        await Assert.That(query.Parameters[0].Value).IsEqualTo(10);
        await Assert.That(query.Parameters[1].Value).IsEqualTo("Ada' @p1");
        await using var connection = CreateMappedWriteDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT \"display\"\"name\" FROM \"mapped\"\"rows\" WHERE row_id = 10";
        await Assert.That(command.ExecuteScalar()).IsEqualTo("Ada' @p1");
    }

    /// <summary>Gets or sets the InsertValueValidatesColumnsAndDoesNotMixInsertStyles value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InsertValueValidatesColumnsAndDoesNotMixInsertStyles()
    {
        var pairedRoot = Queries.CreateInsert<PlainRow>();
        var paired = pairedRoot.Value(row => row.Name, null);
        var snapshot = paired.Build();
        await Assert.That(snapshot.Parameters[0].Value).IsEqualTo(DBNull.Value);
        await Assert.That(() => paired.Value(row => row.Name, "duplicate")).Throws<ArgumentException>();
        await Assert.That(() => pairedRoot.Columns(row => row.Id)).Throws<InvalidOperationException>();
        await Assert.That(() => ((IMultiRowInsertQueryBuilder<PlainRow>)pairedRoot).Values([new PlainRow { Id = 1 }])).Throws<InvalidOperationException>();
        paired.Value(row => row.Id, 1);
        await Assert.That(snapshot.Parameters.Count).IsEqualTo(1);
        await Assert.That(paired.Build().Parameters.Count).IsEqualTo(2);
        await Assert.That(() => Queries.CreateInsert<MappedRow>().Value(row => row.Ignored, "x"))
            .Throws<ArgumentException>();

        var typedColumnsRoot = Queries.CreateInsert<PlainRow>();
        var typedColumns = typedColumnsRoot.Columns(row => row.Id);
        await Assert.That(() => typedColumnsRoot.Value(row => row.Name, "Ada")).Throws<InvalidOperationException>();
        await Assert.That(typedColumns.Values([new PlainRow { Id = 1 }]).Build().Parameters.Count).IsEqualTo(1);

        var columnsRoot = Queries.CreateInsert().Into("Users");
        var columns = columnsRoot.Columns("Id");
        await Assert.That(() => columnsRoot.Value("Name", "Ada")).Throws<InvalidOperationException>();
        await Assert.That(columns.Values(1).Build().Parameters.Count).IsEqualTo(1);
        var strings = Queries.CreateInsert().Into("Users").Value("Id", 1);
        await Assert.That(() => strings.Value("Id", 2)).Throws<ArgumentException>();
        await Assert.That(() => strings.Value(" ", 2)).Throws<ArgumentException>();
        await Assert.That(strings.Build().Parameters.Count).IsEqualTo(1);
    }

    /// <summary>Gets or sets the StringInsertRetainedRootRejectsMixedStylesWithoutLosingValues value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StringInsertRetainedRootRejectsMixedStylesWithoutLosingValues()
    {
        var root = Queries.CreateInsert().Into("Users");
        var single = root.Value("Name", "Ada");

        await Assert.That(() => root.Columns("Id")).Throws<InvalidOperationException>();
        await Assert.That(() => ((IMultiRowInsertQueryBuilder)root).Values(1)).Throws<InvalidOperationException>();

        var query = single.Value("Id", 1).Returning("Id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"Users\" (\"Name\", \"Id\") VALUES (@p0, @p1) RETURNING \"Id\"");
        await Assert.That(query.Parameters[0].Value).IsEqualTo("Ada");
        await Assert.That(query.Parameters[1].Value).IsEqualTo(1);
    }

    /// <summary>Gets or sets the MultiRowInsertPreservesMappingsNullsAndInputSnapshots value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MultiRowInsertPreservesMappingsNullsAndInputSnapshots(bool typed)
    {
        object?[] row = [7, "Ada' @p1"];
        var typedRow = new MappedRow { Id = 7, Name = "Ada' @p1" };
        IBuiltQuery query;
        if (typed)
        {
            var builder = Queries.CreateInsert<MappedRow>()
                .Columns(item => item.Id, item => item.Name)
                .Values([typedRow, new MappedRow { Id = 8, Name = null! }]);
            query = builder.Build();
            builder.Values([new MappedRow { Id = 9, Name = "Later" }]);
        }
        else
        {
            var builder = Queries.CreateInsert().Into("mapped\"rows")
                .Columns("row_id", "display\"name").Values(row).Values(8, null);
            query = builder.Build();
            builder.Values(9, "Later");
        }

        row[1] = "Changed";
        typedRow.Name = "Changed";
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"mapped\"\"rows\" (\"row_id\", \"display\"\"name\") VALUES (@p0, @p1), (@p2, @p3)");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            INSERT INTO "mapped""rows" ("row_id", "display""name")
            VALUES
                (7, 'Ada'' @p1'),
                (8, NULL)
            """.ReplaceLineEndings(Environment.NewLine));
        await Assert.That(query.Parameters.Count).IsEqualTo(4);
        await Assert.That(query.Parameters[3].Value).IsEqualTo(DBNull.Value);
        await using var connection = CreateMappedWriteDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM \"mapped\"\"rows\"";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        command.CommandText = "SELECT row_id, \"display\"\"name\" FROM \"mapped\"\"rows\" ORDER BY row_id";
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(7);
        await Assert.That(reader.GetString(1)).IsEqualTo("Ada' @p1");
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(8);
        await Assert.That(reader.IsDBNull(1)).IsTrue();
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the InsertManyRejectsInvalidRowsWithoutAddingPartialResults value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InsertManyRejectsInvalidRowsWithoutAddingPartialResults()
    {
        var insert = Queries.CreateInsert<PlainRow>();
        await Assert.That(() => ((IMultiRowInsertQueryBuilder<PlainRow>)insert).Values([new PlainRow()])).Throws<InvalidOperationException>();
        var columns = insert.Columns(row => row.Id, row => row.Name);
        await Assert.That(() => columns.Values(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => columns.Values([])).Throws<ArgumentException>();
        await Assert.That(() => columns.Values([new PlainRow { Id = 1 }, null!])).Throws<ArgumentNullException>();
        await Assert.That(() => ((IMultiRowInsertQueryBuilder<PlainRow>)columns).Build()).Throws<InvalidOperationException>();
        var rows = columns.Values(new List<PlainRow> { new() { Id = 2, Name = "Ada" } });
        await Assert.That(() => columns.Columns(row => row.Name)).Throws<InvalidOperationException>();
        var query = rows.Build();
        await Assert.That(query.Sql).IsEqualTo("INSERT INTO \"PlainRow\" (\"Id\", \"Name\") VALUES (@p0, @p1)");
        await Assert.That(query.Parameters[0].Value).IsEqualTo(2);
        await Assert.That(query.Parameters[1].Value).IsEqualTo("Ada");
    }

    /// <summary>Gets or sets the InsertManyPreservesExistingRowsWhenEnumerationFails value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InsertManyPreservesExistingRowsWhenEnumerationFails()
    {
        var builder = Queries.CreateInsert<PlainRow>()
            .Columns(row => row.Id, row => row.Name)
            .Values([new PlainRow { Id = 1, Name = "Ada" }]);
        var snapshot = builder.Build();

        await Assert.That(() => builder.Values(FailingRows())).Throws<InvalidOperationException>()
            .WithMessage("Enumeration failed.");
        await Assert.That(builder.Build().Sql).IsEqualTo(snapshot.Sql);
        await Assert.That(builder.Build().Parameters.Count).IsEqualTo(2);

        var query = builder.Values([new PlainRow { Id = 3, Name = "Grace" }]).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"PlainRow\" (\"Id\", \"Name\") VALUES (@p0, @p1), (@p2, @p3)");
        await Assert.That(query.Parameters[2].Value).IsEqualTo(3);

        static IEnumerable<PlainRow> FailingRows()
        {
            yield return new PlainRow { Id = 2, Name = "Incomplete" };
            throw new InvalidOperationException("Enumeration failed.");
        }
    }

    /// <summary>Gets or sets the UpdateCombinesAssignmentsAndGroupedFilters value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UpdateCombinesAssignmentsAndGroupedFilters(bool typed)
    {
        var query = typed
            ? Queries.CreateUpdate<MappedRow>()
                .Set(row => row.Name, "Changed' @p0").Set(row => row.Id, 70)
                .Where(group => group.Where(row => row.Id, WhereOperator.Equal, 7)
                    .OrWhere(row => row.Id, WhereOperator.Equal, 8))
                .AndWhere(row => row.Name, WhereOperator.IsNotNull).Build()
            : Queries.CreateUpdate().Table("mapped\"rows")
                .Set("display\"name", "Changed' @p0").Set("row_id", 70)
                .Where(group => group.Where("row_id", WhereOperator.Equal, 7)
                    .OrWhere("row_id", WhereOperator.Equal, 8))
                .AndWhere("display\"name", WhereOperator.IsNotNull).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "UPDATE \"mapped\"\"rows\" SET \"display\"\"name\" = @p0, \"row_id\" = @p1 WHERE (\"row_id\" = @p2 OR \"row_id\" = @p3) AND \"display\"\"name\" IS NOT NULL");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            UPDATE "mapped""rows"
            SET
                "display""name" = 'Changed'' @p0',
                "row_id" = 70
            WHERE
                (
                    "row_id" = 7
                    OR "row_id" = 8
                )
                AND "display""name" IS NOT NULL
            """.ReplaceLineEndings(Environment.NewLine));
        await using var connection = CreateMappedWriteDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT row_id, \"display\"\"name\" FROM \"mapped\"\"rows\" ORDER BY row_id";
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add($"{reader.GetInt32(0)}:{(reader.IsDBNull(1) ? "null" : reader.GetString(1))}");
        }

        await Assert.That(string.Join(",", rows)).IsEqualTo("8:null,9:Other,70:Changed' @p0");
    }

    /// <summary>Gets or sets the NullAssignmentsAreBoundAsDatabaseNull value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NullAssignmentsAreBoundAsDatabaseNull()
    {
        var query = Queries.CreateUpdate<PlainRow>().Set(row => row.Name, null)
            .Where(row => row.Id, WhereOperator.Equal, 1).Build();
        await Assert.That(query.Sql).IsEqualTo("UPDATE \"PlainRow\" SET \"Name\" = @p0 WHERE \"Id\" = @p1");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            UPDATE "PlainRow"
            SET
                "Name" = NULL
            WHERE
                "Id" = 1
            """.ReplaceLineEndings(Environment.NewLine));
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER, Name TEXT); INSERT INTO PlainRow VALUES (1, 'Ada'), (2, 'Grace')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT Name FROM PlainRow ORDER BY Id";
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.IsDBNull(0)).IsTrue();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Grace");
    }

    /// <summary>Gets or sets the DeleteUsesOrGroupsAndNullPredicates value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DeleteUsesOrGroupsAndNullPredicates(bool typed)
    {
        var query = typed
            ? Queries.CreateDelete<UserRow>().Where(user => user.Id, WhereOperator.Equal, 1)
                .OrWhere(group => group.Where(user => user.Name, WhereOperator.IsNull)
                    .AndWhere(user => user.Id, WhereOperator.GreaterThan, 2)).Build()
            : Queries.CreateDelete().From("Users").Where("Id", WhereOperator.Equal, 1)
                .OrWhere(group => group.Where("Name", WhereOperator.IsNull)
                    .AndWhere("Id", WhereOperator.GreaterThan, 2)).Build();
        await Assert.That(query.Sql).IsEqualTo("DELETE FROM \"Users\" WHERE \"Id\" = @p0 OR (\"Name\" IS NULL AND \"Id\" > @p1)");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, 99, NULL), (4, 99, 'Other')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        command.CommandText = "SELECT Id FROM Users ORDER BY Id";
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("2,4");
    }

    /// <summary>Gets or sets the WritesSupportCorrelatedExistsAndNotExists value.</summary>
    /// <param name="typed">The typed value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesSupportCorrelatedExistsAndNotExists(bool typed)
    {
        var update = typed
            ? Queries.CreateUpdate<UserRow>().Set(user => user.Name, "Matched")
                .Where(group => group.WhereExists<DepartmentRow>(
                    query =>
                        query.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                    (user, department) => user.DepartmentId == department.Id)).Build()
            : Queries.CreateUpdate().Table("Users").Set("Name", "Matched")
                .Where(group => group.WhereExists(query => query.From("Departments", "d")
                    .WhereColumns("department_key", WhereOperator.Equal, "department_id", rightAlias: "Users")
                    .Where("label", WhereOperator.Equal, "Engineering"))).Build();
        var delete = typed
            ? Queries.CreateDelete<UserRow>()
                .Where(group => group.WhereNotExists<DepartmentRow>(
                    query => { },
                    (user, department) => user.DepartmentId == department.Id)).Build()
            : Queries.CreateDelete().From("Users")
                .Where(group => group.WhereNotExists(query => query.From("Departments", "d")
                    .WhereColumns("department_key", WhereOperator.Equal, "department_id", rightAlias: "Users"))).Build();
        await Assert.That(update.Parameters[0].Value).IsEqualTo("Matched");
        await Assert.That(update.Parameters[1].Value).IsEqualTo("Engineering");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, update);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        SetQuery(command, delete);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT Id, Name FROM Users";
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.GetString(1)).IsEqualTo("Matched");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the UnfilteredWritesRequireExplicitOptInAndKeepExistingFilters value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task UnfilteredWritesRequireExplicitOptInAndKeepExistingFilters()
    {
        var update = Queries.CreateUpdate<UserRow>().Set(user => user.Name, "All");
        var delete = Queries.CreateDelete<UserRow>();
        await Assert.That(() => ((IUpdateReadyQueryBuilder<UserRow>)update).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => ((IDeleteReadyQueryBuilder<UserRow>)delete).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => ((IUpdateReadyQueryBuilder)Queries.CreateUpdate().Table("Users").Set("Name", "All")).Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => ((IDeleteReadyQueryBuilder)Queries.CreateDelete().From("Users")).Build()).Throws<InvalidOperationException>();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, Queries.CreateUpdate().Table("Users").Set("Name", "One")
            .Where("Id", WhereOperator.Equal, 1).AllowAllRows().Build());
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        SetQuery(command, update.AllowAllRows().Build());
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        SetQuery(command, delete.AllowAllRows().Build());
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
    }

    /// <summary>Gets or sets the InvalidWriteInputsDoNotAddPartialColumnsAssignmentsOrFilters value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidWriteInputsDoNotAddPartialColumnsAssignmentsOrFilters()
    {
        var insert = Queries.CreateInsert().Into("Users").Columns("Id");
        await Assert.That(() => insert.Columns("Name", "Id")).Throws<ArgumentException>();
        await Assert.That(() => insert.Values()).Throws<ArgumentException>();
        await Assert.That(() => insert.Values(null!)).Throws<ArgumentNullException>();
        await Assert.That(insert.Values(1).Build().Sql).IsEqualTo("INSERT INTO \"Users\" (\"Id\") VALUES (@p0)");
        var mismatched = Queries.CreateInsert().Into("Users").Columns("Id");
        await Assert.That(() => mismatched.Values(1, "Ada")).Throws<ArgumentException>();
        await Assert.That(mismatched.Columns("Name").Values(1, "Ada").Build().Parameters.Count).IsEqualTo(2);
        await Assert.That(() => ((IMultiRowInsertQueryBuilder)Queries.CreateInsert()).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => ((IMultiRowInsertQueryBuilder<UserRow>)Queries.CreateInsert<UserRow>()).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateInsert<MappedRow>().Columns(row => row.Ignored)).Throws<ArgumentException>();

        var update = Queries.CreateUpdate<MappedRow>().Set(row => row.Id, 70);
        await Assert.That(() => update.Set(row => row.Id, 80)).Throws<ArgumentException>();
        await Assert.That(() => update.Set(row => row.Ignored, "Ignored")).Throws<ArgumentException>();
        await Assert.That(() => update.Where(group => { })).Throws<ArgumentException>();
        await Assert.That(() => update.Where(group =>
        {
            group.Where(row => row.Id, WhereOperator.Equal, 7);
            throw new InvalidOperationException("Callback failed.");
        })).Throws<InvalidOperationException>();
        await Assert.That(() => ((IUpdateReadyQueryBuilder<MappedRow>)update).Build()).Throws<InvalidOperationException>();
        await Assert.That(update.Where(row => row.Id, WhereOperator.Equal, 7).Build().ToString(formatted: true, inlineParameters: true))
            .IsEqualTo(
                """
                UPDATE "mapped""rows"
                SET
                    "row_id" = 70
                WHERE
                    "row_id" = 7
                """.ReplaceLineEndings(Environment.NewLine));
        await Assert.That(() => ((IUpdateFilterQueryBuilder<UserRow>)Queries.CreateUpdate<UserRow>()).Where(user => user.Id, WhereOperator.Equal, 1).Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => ((IDeleteReadyQueryBuilder)Queries.CreateDelete()).AllowAllRows().Build()).Throws<InvalidOperationException>();
        var delete = Queries.CreateDelete<MappedRow>();
        await Assert.That(() => delete.Where(row => row.Ignored, WhereOperator.Equal, "Ignored")).Throws<ArgumentException>();
        await Assert.That(() => delete.Where(row => row.Name.Length, WhereOperator.Equal, 1)).Throws<ArgumentException>();
        await Assert.That(() => ((IDeleteReadyQueryBuilder<MappedRow>)delete).Build()).Throws<InvalidOperationException>();
    }

    /// <summary>Gets or sets the CreateMappedWriteDatabase value.</summary>
    /// <returns>The operation result.</returns>
    private static SqliteConnection CreateMappedWriteDatabase()
    {
        var connection = CreateJoinDatabase();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE "mapped""rows" (row_id INTEGER, "display""name" TEXT);
                INSERT INTO "mapped""rows" VALUES (7, 'Ada'), (8, NULL), (9, 'Other');
                """;
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
