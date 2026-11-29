// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Checks returning lists and their order distinguish cached SQL while values stay per-query.</summary>
    /// <param name="update">Whether to build UPDATE instead of DELETE.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteReturningListsHaveDistinctCacheShapes(bool update)
    {
        var factory = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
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
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache, new DictionaryMetadataCache());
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
            await Assert.That(update.ToString(true)).IsEqualTo(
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
        await Assert.That(query.ToString(true)).IsEqualTo(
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
        await Assert.That(query.ToString(true)).IsEqualTo(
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
        await Assert.That(query.ToString(true)).IsEqualTo(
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
        await Assert.That(query.ToString(true)).IsEqualTo(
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
        await Assert.That(update.Where(row => row.Id, WhereOperator.Equal, 7).Build().ToString(true))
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
