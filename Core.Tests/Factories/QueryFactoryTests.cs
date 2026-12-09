// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Factories;

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

/// <summary>Gets or sets the QueryFactoryTests value.</summary>
public sealed class QueryFactoryTests
{
    /// <summary>Checks omitted and null caches reuse SQL while retaining current mapped parameter values.</summary>
    /// <param name="explicitNull">Whether to pass null explicitly for both caches.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DefaultCachesReuseSqlAndKeepParameterValuesSeparate(bool explicitNull)
    {
        var factory = explicitNull
            ? new SqlQueryBuilder(new SqliteDialect(), queryCache: null, metadataCache: null)
            : new SqlQueryBuilder(new SqliteDialect());
        var first = factory.CreateSelect<CachedRow>().Select([row => row.Id])
            .Where(row => row.Name, WhereOperator.Equal, "Ada").Build();
        var second = factory.CreateSelect<CachedRow>().Select([row => row.Id])
            .Where(row => row.Name, WhereOperator.Equal, "Grace").Build();
        var otherFactory = new SqlQueryBuilder(new SqliteDialect());
        var other = otherFactory.CreateSelect<CachedRow>().Select([row => row.Id])
            .Where(row => row.Name, WhereOperator.Equal, "Other").Build();

        await Assert.That(first.Sql).IsEqualTo(
            "SELECT \"row_id\" FROM \"cache_rows\" WHERE \"display_name\" = @p0");
        await Assert.That(ReferenceEquals(first.Sql, second.Sql)).IsTrue();
        await Assert.That(ReferenceEquals(first.Sql, other.Sql)).IsFalse();
        await Assert.That(first.Parameters[0].Value).IsEqualTo("Ada");
        await Assert.That(second.Parameters[0].Value).IsEqualTo("Grace");
    }

    /// <summary>Checks custom dialects cannot accidentally generate built-in upsert clause structures.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CustomDialectsRejectUpserts()
    {
        var insert = new SqlQueryBuilder(new FailingLiteralDialect())
            .CreateInsert().Into("Rows").Value("Id", 1);
        await Assert.That(() => insert.OnConflict("Id")).Throws<NotSupportedException>();
        await Assert.That(() => insert.OnDuplicateKeyUpdate()).Throws<NotSupportedException>();
        await Assert.That(insert.Build().Sql).IsEqualTo("INSERT INTO \"Rows\" (\"Id\") VALUES (@p0)");
    }

    /// <summary>Checks explicit schemas, escaped identifier parts, and every typed table target.</summary>
    /// <param name="database">The dialect to test.</param>
    /// <param name="cached">Whether to cache rendered SQL.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("sqlite", false)]
    [Arguments("sqlite", true)]
    [Arguments("postgres", false)]
    [Arguments("postgres", true)]
    [Arguments("mysql", false)]
    [Arguments("mysql", true)]
    [Arguments("mariadb", false)]
    [Arguments("mariadb", true)]
    public async Task ExplicitSchemasAreQuotedAcrossTypedBuilders(string database, bool cached)
    {
        ISqlDialect dialect = database switch
        {
            "sqlite" => new SqliteDialect(),
            "postgres" => new PostgreSqlDialect(),
            "mysql" => new MySqlDialect(),
            "mariadb" => new MariaDbDialect(),
            _ => throw new ArgumentOutOfRangeException(nameof(database)),
        };
        var factory = new SqlQueryBuilder(dialect, cached ? new MemoryQueryCache() : new NoCacheQueryCache());
        var table = database is "mysql" or "mariadb"
            ? "`sales\".``archive`.`Rows\".``part`"
            : "\"sales\"\".`archive\".\"Rows\"\".`part\"";
        var id = dialect.QuoteIdentifier("Id");
        var t0 = dialect.QuoteIdentifier("t0");
        var t1 = dialect.QuoteIdentifier("t1");
        var main = dialect.QuoteIdentifier("main") + "." + dialect.QuoteIdentifier("Rows");
        var first = factory.CreateSelect<EscapedSchemaRow>().Select([row => row.Id])
            .Where(row => row.Id, WhereOperator.Equal, 1).Build();
        var repeated = factory.CreateSelect<EscapedSchemaRow>().Select([row => row.Id])
            .Where(row => row.Id, WhereOperator.Equal, 2).Build();
        await Assert.That(first.Sql).IsEqualTo($"SELECT {id} FROM {table} WHERE {id} = @p0");
        await Assert.That(repeated.Sql).IsEqualTo(first.Sql);
        await Assert.That(repeated.Parameters[0].Value).IsEqualTo(2);
        await Assert.That(factory.CreateInsert<EscapedSchemaRow>().Value(row => row.Id, 1).Build().Sql)
            .IsEqualTo($"INSERT INTO {table} ({id}) VALUES (@p0)");
        await Assert.That(factory.CreateUpdate<EscapedSchemaRow>().Set(row => row.Id, 2)
            .Where(row => row.Id, WhereOperator.Equal, 1).Build().Sql)
            .IsEqualTo($"UPDATE {table} SET {id} = @p0 WHERE {id} = @p1");
        await Assert.That(factory.CreateDelete<EscapedSchemaRow>().Where(row => row.Id, WhereOperator.Equal, 1).Build().Sql)
            .IsEqualTo($"DELETE FROM {table} WHERE {id} = @p0");
        await Assert.That(factory.CreateTable<EscapedSchemaRow>().Column(row => row.Id, ColumnType.Integer, nullable: false).Build().Sql)
            .IsEqualTo($"CREATE TABLE {table} ({id} INTEGER NOT NULL)");
        var overridden = factory.CreateTable<SchemaRow>("Other").Column(row => row.Id, ColumnType.Integer).Build().Sql;
        await Assert.That(overridden).IsEqualTo($"CREATE TABLE {dialect.QuoteIdentifier("main")}.{dialect.QuoteIdentifier("Other")} ({id} INTEGER)");
        await Assert.That(factory.CreateTable<SchemaRow>(schema: "archive").Column(row => row.Id, ColumnType.Integer).Build().Sql)
            .IsEqualTo($"CREATE TABLE {dialect.QuoteIdentifier("archive")}.{dialect.QuoteIdentifier("Rows")} ({id} INTEGER)");
        await Assert.That(factory.CreateTable<SchemaRow>("Other", "archive").Column(row => row.Id, ColumnType.Integer).Build().Sql)
            .IsEqualTo($"CREATE TABLE {dialect.QuoteIdentifier("archive")}.{dialect.QuoteIdentifier("Other")} ({id} INTEGER)");
        await Assert.That(factory.CreateTable<SchemaRow>("Other").Column(row => row.Id, ColumnType.Integer).Build().Sql).IsEqualTo(overridden);
        await Assert.That(factory.CreateAlterTable<EscapedSchemaRow>().RenameTable("Renamed").Build().Sql)
            .IsEqualTo($"ALTER TABLE {table} RENAME TO {dialect.QuoteIdentifier("Renamed")}");
        await Assert.That(factory.CreateSelect<EscapedSchemaRow>().Select([row => row.Id])
            .Join<SchemaRow>(JoinType.Inner, (row, other) => row.Id == other.Id).Build().Sql)
            .IsEqualTo($"SELECT {t0}.{id} FROM {table} AS {t0} INNER JOIN {main} AS {t1} ON {t0}.{id} = {t1}.{id}");
        await Assert.That(factory.CreateSelect<SchemaRow>().Select([row => row.Id])
            .WhereInSubquery<EscapedSchemaRow>(row => row.Id, sub => sub.Select([row => row.Id])).Build().Sql)
            .IsEqualTo($"SELECT {id} FROM {main} WHERE {id} IN (SELECT {id} FROM {table})");

        if (database != "sqlite")
        {
            await Assert.That(factory.CreateTable<SchemaRow>().Column(row => row.Id, ColumnType.Integer, nullable: false).ForeignKey<EscapedSchemaRow>([row => row.Id], row => row.Id).Build().Sql)
                .IsEqualTo($"CREATE TABLE {main} ({id} INTEGER NOT NULL, FOREIGN KEY ({id}) REFERENCES {table} ({id}))");
            await Assert.That(factory.CreateAlterTable<SchemaRow>().AddForeignKey<EscapedSchemaRow>("fk", [row => row.Id], row => row.Id).Build().Sql)
                .IsEqualTo($"ALTER TABLE {main} ADD CONSTRAINT {dialect.QuoteIdentifier("fk")} FOREIGN KEY ({id}) REFERENCES {table} ({id})");
        }
    }

    /// <summary>Checks that literal dotted names and identical names in different schemas never share SQL.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SchemaMappingsHaveDistinctCacheKeys()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var main = factory.CreateSelect<SchemaRow>().Select([row => row.Id]).Build();
        var archive = factory.CreateSelect<ArchiveSchemaRow>().Select([row => row.Id]).Build();
        var literal = factory.CreateSelect().From("main.Rows").Select("Id").Build();
        var unqualified = factory.CreateSelect().From("Rows").Select("Id").Build();
        await Assert.That(main.Sql).IsEqualTo("SELECT \"Id\" FROM \"main\".\"Rows\"");
        await Assert.That(archive.Sql).IsEqualTo("SELECT \"Id\" FROM \"archive\".\"Rows\"");
        await Assert.That(literal.Sql).IsEqualTo("SELECT \"Id\" FROM \"main.Rows\"");
        await Assert.That(unqualified.Sql).IsEqualTo("SELECT \"Id\" FROM \"Rows\"");
        await Assert.That(factory.CreateSelect<SchemaRow>().Select([row => row.Id]).Build().Sql).IsEqualTo(main.Sql);
    }

    /// <summary>Executes mapped queries against SQLite main and attached databases.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExplicitSchemasExecuteInSqlite(bool cached)
    {
        var factory = new SqlQueryBuilder(new SqliteDialect(), cached ? new MemoryQueryCache() : new NoCacheQueryCache());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "ATTACH DATABASE ':memory:' AS archive; PRAGMA foreign_keys = ON;";
        await command.ExecuteNonQueryAsync();
        command.CommandText = factory.CreateTable<SchemaRow>().Column(row => row.Id, ColumnType.Integer).PrimaryKey(row => row.Id).Build().Sql + "; "
            + factory.CreateTable<ArchiveSchemaRow>().Column(row => row.Id, ColumnType.Integer).Build().Sql;
        await command.ExecuteNonQueryAsync();

        async Task<int> Execute(IBuiltQuery query)
        {
            command.CommandText = query.Sql;
            command.Parameters.Clear();
            foreach (var parameter in query.Parameters)
            {
                command.Parameters.AddWithValue(parameter.Name, parameter.Value);
            }

            return await command.ExecuteNonQueryAsync();
        }

        await Execute(factory.CreateInsert<SchemaRow>().Value(row => row.Id, 1).Build());
        await Execute(factory.CreateInsert<ArchiveSchemaRow>().Value(row => row.Id, 1).Build());
        command.CommandText = factory.CreateSelect<SchemaRow>().Select([row => row.Id])
            .Join<ArchiveSchemaRow>(JoinType.Inner, (row, archive) => row.Id == archive.Id).Build().Sql;
        command.Parameters.Clear();
        await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo(1L);
        await Assert.That(await Execute(factory.CreateUpdate<SchemaRow>().Set(row => row.Id, 2)
            .Where(group => group.WhereExists<ArchiveSchemaRow>(sub => { }, (row, archive) => row.Id == archive.Id)).Build()))
            .IsEqualTo(1);
        await Assert.That(await Execute(factory.CreateDelete<SchemaRow>().Where(row => row.Id, WhereOperator.Equal, 2).Build()))
            .IsEqualTo(1);
        await Execute(factory.CreateAlterTable<ArchiveSchemaRow>().RenameColumn(row => row.Id, "NewId").Build());

        command.Parameters.Clear();
        command.CommandText = factory.CreateTable<MainChildRow>().Column(row => row.Id, ColumnType.Integer).ForeignKey<SchemaRow>([row => row.Id], row => row.Id).Build().Sql;
        await command.ExecuteNonQueryAsync();
        await Assert.That(() => Execute(factory.CreateInsert<MainChildRow>().Value(row => row.Id, 99).Build()))
            .Throws<SqliteException>();
        await Assert.That(() => factory.CreateTable<MainChildRow>().Column(row => row.Id, ColumnType.Integer).ForeignKey<ArchiveSchemaRow>([row => row.Id], row => row.Id).Build())
            .Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the MetadataCacheRejectsNullFactoriesAndIncompatibleKeyTypes value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MetadataCacheRejectsNullFactoriesAndIncompatibleKeyTypes()
    {
        var cache = new DictionaryMetadataCache();
        await Assert.That(() => cache.GetOrAdd<object>("null", () => null!)).Throws<InvalidOperationException>();
        await Assert.That(() => cache.GetOrAdd<object>("null", () => new object())).Throws<InvalidOperationException>();
        var cached = cache.GetOrAdd("key", () => "first");
        await Assert.That(cached).IsEqualTo("first");
        await Assert.That(() => cache.GetOrAdd("key", () => new System.Text.StringBuilder())).Throws<InvalidOperationException>();
    }

    /// <summary>Gets or sets the NoCacheInvokesFactoryOnEveryCallAndWorksWithQueries value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NoCacheInvokesFactoryOnEveryCallAndWorksWithQueries()
    {
        var cache = new NoCacheQueryCache();
        var calls = 0;
        var first = cache.GetOrAdd("key", () => new string(['v']));
        var second = cache.GetOrAdd("key", () =>
        {
            calls++;
            return new string(['v']);
        });
        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        await Assert.That(calls).IsEqualTo(1);

        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var sql = factory.CreateSelect<CachedRow>().Select([row => row.Name]).Build().Sql;
        await Assert.That(sql).IsEqualTo("SELECT \"display_name\" FROM \"cache_rows\"");
        await Assert.That(factory.CreateSelect<CachedRow>().Select([row => row.Name]).Build().Sql).IsEqualTo(sql);
    }

    /// <summary>Gets or sets the NoCacheRejectsInvalidInputsAndPropagatesFactoryErrors value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NoCacheRejectsInvalidInputsAndPropagatesFactoryErrors()
    {
        var cache = new NoCacheQueryCache();
        await Assert.That(() => cache.GetOrAdd(null!, () => "value")).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd("key", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd("key", () => null!)).Throws<InvalidOperationException>();
        await Assert.That(() => cache.GetOrAdd("key", () => throw new ArgumentException("Factory failed.")))
            .Throws<ArgumentException>().WithMessage("Factory failed.");
    }

    /// <summary>Gets or sets the SqlCacheReusesStatementsWithoutCachingParameters value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SqlCacheReusesStatementsWithoutCachingParameters()
    {
        var cache = new RecordingQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var first = factory.CreateSelect<CachedRow>().Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, "first-secret").Build();
        var second = factory.CreateSelect<CachedRow>().Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, "second-secret").Build();

        await Assert.That(ReferenceEquals(first.Sql, second.Sql)).IsTrue();
        await Assert.That(cache.Keys.Count).IsEqualTo(2);
        await Assert.That(cache.FactoryValues.Count).IsEqualTo(1);
        await Assert.That(cache.Keys[0]).IsEqualTo(cache.Keys[1]);
        await Assert.That(cache.Keys[0] == first.Sql).IsFalse();
        await Assert.That(cache.Keys[0].Contains("secret")).IsFalse();
        await Assert.That(cache.FactoryValues[0]).IsEqualTo(first.Sql);
        await Assert.That(first.Sql.Contains("secret")).IsFalse();
        await Assert.That(first.Parameters[0].Value).IsEqualTo("first-secret");
        await Assert.That(second.Parameters[0].Value).IsEqualTo("second-secret");
        await Assert.That(second.ToString(formatted: false, inlineParameters: true)!.Contains("'second-secret'")).IsTrue();
    }

    /// <summary>Gets or sets the AllQueryBuildersCacheRenderedSql value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task AllQueryBuildersCacheRenderedSql()
    {
        var cache = new RecordingQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        IBuiltQuery[] queries =
        [
            factory.CreateSelect().Select("Name").From("Rows").Where("Name", WhereOperator.Equal, "select-secret").Build(),
            factory.CreateSelect<CachedRow>().Select(row => new { row.Name }).Build(),
            factory.CreateInsert().Into("Rows").Value("Name", "insert-secret").Build(),
            factory.CreateUpdate().Table("Rows").Set("Name", "update-secret").Where("Id", WhereOperator.Equal, 1).Build(),
            factory.CreateDelete().From("Rows").Where("Name", WhereOperator.Equal, "delete-secret").Build(),
            factory.CreateTable().Table("Rows").Column("Name", ColumnType.Text).Default("Name", "literal-default").Build(),
        ];

        await Assert.That(cache.Keys.Count).IsEqualTo(queries.Length);
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(cache.Keys[index] == queries[index].Sql).IsFalse();
            await Assert.That(cache.FactoryValues[index]).IsEqualTo(queries[index].Sql);
        }

        await Assert.That(cache.Keys.Take(5).All(key => !key.Contains("-secret"))).IsTrue();
        await Assert.That(cache.Keys[5].Contains("'literal-default'")).IsTrue();
    }

    /// <summary>Tests cache separation for shapes, dialects, and literal defaults.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SqlCacheSeparatesDifferentShapesAndDialects()
    {
        var cache = new RecordingQueryCache();
        var sqlite = new SqlQueryBuilder(new SqliteDialect(), cache);
        var mysql = new SqlQueryBuilder(new MySqlDialect(), cache);
        var first = sqlite.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.In, new[] { 1, 2 }).Build();
        var same = sqlite.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.In, new[] { 3, 4 }).Build();
        var differentLength = sqlite.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.In, new[] { 1 }).Build();
        var nullValue = sqlite.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.Equal, null).Build();
        var otherDialect = mysql.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.In, new[] { 5, 6 }).Build();
        var firstDefault = sqlite.CreateTable().Table("Rows").Column("Name", ColumnType.Text).Default("Name", "A").Build();
        var secondDefault = sqlite.CreateTable().Table("Rows").Column("Name", ColumnType.Text).Default("Name", "B").Build();

        await Assert.That(cache.FactoryValues.Count).IsEqualTo(6);
        await Assert.That(cache.Keys[0]).IsEqualTo(cache.Keys[1]);
        await Assert.That(first.Sql).IsEqualTo(same.Sql);
        await Assert.That(same.Parameters[0].Value).IsEqualTo(3);
        await Assert.That(same.Parameters[1].Value).IsEqualTo(4);
        await Assert.That(differentLength.Sql == first.Sql).IsFalse();
        await Assert.That(nullValue.Sql.Contains("IS NULL")).IsTrue();
        await Assert.That(otherDialect.Sql.Contains("`Rows`")).IsTrue();
        await Assert.That(firstDefault.Sql.Contains("'A'")).IsTrue();
        await Assert.That(secondDefault.Sql.Contains("'B'")).IsTrue();
    }

    /// <summary>Tests cached parameter offsets for identifiers resembling placeholders.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CachedSqlPreservesParameterOffsetsAndCurrentValues()
    {
        var cache = new RecordingQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var first = factory.CreateUpdate().Table("@p0").Set("@p1", "first")
            .Where("@p0", WhereOperator.Between, "a", "b").Build();
        var second = factory.CreateUpdate().Table("@p0").Set("@p1", "second")
            .Where("@p0", WhereOperator.Between, "c", "d").Build();

        await Assert.That(cache.FactoryValues.Count).IsEqualTo(1);
        await Assert.That(first.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            UPDATE "@p0"
            SET
                "@p1" = 'first'
            WHERE
                "@p0" BETWEEN 'a' AND 'b'
            """.ReplaceLineEndings(Environment.NewLine));
        await Assert.That(second.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            UPDATE "@p0"
            SET
                "@p1" = 'second'
            WHERE
                "@p0" BETWEEN 'c' AND 'd'
            """.ReplaceLineEndings(Environment.NewLine));
    }

    /// <summary>Tests that cached schema preparation preserves MySQL validation order.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CachedSchemasPreserveDialectValidationOrder()
    {
        IQueryCache[] caches = [new MemoryQueryCache(), new NoCacheQueryCache()];
        foreach (var cache in caches)
        {
            var factory = new SqlQueryBuilder(new MySqlDialect(), cache);
            var unsupported = factory.CreateTable().Table("Rows")
                .Column("Zone", ColumnType.TimestampWithTimeZone)
                .Default("Zone", new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
            await Assert.That(() => unsupported.Build()).Throws<NotSupportedException>()
                .WithMessage("MySQL does not support column type TimestampWithTimeZone.");

            var invalidKey = factory.CreateTable().Table("Rows")
                .Column("Name", ColumnType.Text).PrimaryKey("Name")
                .Column("Zone", ColumnType.TimestampWithTimeZone)
                .Default("Zone", new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
            await Assert.That(() => invalidKey.Build()).Throws<NotSupportedException>()
                .WithMessage("MySQL keys on TEXT or BLOB require an index prefix, which this builder does not support.");
        }
    }

    /// <summary>Tests parameter ordering through cached projections and nested queries.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task CachedProjectionBindsFreshParametersInRenderOrder()
    {
        var cache = new RecordingQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        IBuiltQuery Build(int source, int outer) => factory.CreateSelect<CachedRow>()
            .Where(row => row.Id, WhereOperator.GreaterThan, source)
            .Select(row => new { Offset = row.Id + 10 })
            .Where(row => row.Offset, WhereOperator.GreaterThan, outer).Build();

        var first = Build(1, 2);
        var second = Build(3, 4);
        await Assert.That(cache.FactoryValues.Count).IsEqualTo(1);
        await Assert.That(second.Sql).IsEqualTo(first.Sql);
        await Assert.That(second.Parameters.Count).IsEqualTo(3);
        await Assert.That(second.Parameters[0].Value).IsEqualTo(10);
        await Assert.That(second.Parameters[1].Value).IsEqualTo(3);
        await Assert.That(second.Parameters[2].Value).IsEqualTo(4);
        await Assert.That(second.ToString(formatted: false, inlineParameters: true)!.Contains("> 3")).IsTrue();
        await Assert.That(second.ToString(formatted: false, inlineParameters: true)!.Contains("> 4")).IsTrue();
    }

    /// <summary>Compares cached nested queries with freshly rendered queries.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CachedNestedQueriesMatchUncachedRendering()
    {
        var cache = new RecordingQueryCache();
        var cached = new SqlQueryBuilder(new SqliteDialect(), cache);
        var uncached = new SqlQueryBuilder(new SqliteDialect(), new NoCacheQueryCache());
        static IBuiltQuery Build(SqlQueryBuilder factory, string outer, string inner) =>
            factory.CreateSelect().Select("Id").From("Users", "u")
                .Where("Name", WhereOperator.Equal, outer)
                .WhereExists(sub => sub.From("Departments", "d").Where("Name", WhereOperator.Equal, inner)).Build();

        Build(cached, "first", "initial");
        var actual = Build(cached, "second", "changed");
        var expected = Build(uncached, "second", "changed");
        await Assert.That(cache.FactoryValues.Count).IsEqualTo(1);
        await Assert.That(actual.Sql).IsEqualTo(expected.Sql);
        await Assert.That(actual.ToString(formatted: false, inlineParameters: true)).IsEqualTo(expected.ToString(formatted: false, inlineParameters: true));
        await Assert.That(actual.Parameters[0].Value).IsEqualTo("second");
        await Assert.That(actual.Parameters[1].Value).IsEqualTo("changed");
    }

    /// <summary>Tests concurrent cache hits with distinct parameter values.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ConcurrentCacheHitsKeepParametersSeparate()
    {
        var cache = new ConcurrentRecordingQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var queries = await Task.WhenAll(Enumerable.Range(0, 64).Select(id => Task.Run(() =>
            factory.CreateSelect().Select("Id").From("Rows").Where("Id", WhereOperator.Equal, id).Build())));

        await Assert.That(cache.Initializations).IsEqualTo(1);
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(queries[index].Parameters[0].Value).IsEqualTo(index);
        }
    }

    /// <summary>Tests caches that return equal but different SQL string instances.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CopyingCacheStillBindsCurrentParameters()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect(), new CopyingQueryCache());
        var first = factory.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.Equal, 1).Build();
        var second = factory.CreateSelect().Select("Name").From("Rows").Where("Id", WhereOperator.Equal, 2).Build();
        await Assert.That(second.Sql).IsEqualTo(first.Sql);
        await Assert.That(second.Parameters[0].Value).IsEqualTo(2);
        await Assert.That(second.ToString(formatted: false, inlineParameters: true)!.Contains("= 2")).IsTrue();
    }

    /// <summary>Tests that potentially mutable custom dialects bypass SQL caching.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectsBypassSqlCache()
    {
        var cache = new RecordingQueryCache();
        var factory = new SqlQueryBuilder(new FailingLiteralDialect(), cache);
        factory.CreateSelect().Select("Id").From("Rows").Build();
        factory.CreateSelect().Select("Id").From("Rows").Build();
        await Assert.That(cache.Keys.Count).IsEqualTo(0);
    }

    /// <summary>Gets or sets the SharedCacheKeepsModelsAndQueryValuesSeparate value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SharedCacheKeepsModelsAndQueryValuesSeparate()
    {
        var cache = new CountingCache();
        var sqlite = new SqlQueryBuilder(new SqliteDialect(), metadataCache: cache);
        var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), metadataCache: cache);
        var first = sqlite.CreateSelect<CachedRow>().Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, "First").Build();
        var other = sqlite.CreateSelect<OtherRow>().Select([row => row.Name]).Build();
        var initialized = cache.Initializations;
        var second = postgres.CreateSelect<CachedRow>().Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, "Second").Build();
        await Assert.That(initialized > 0).IsTrue();
        await Assert.That(cache.Initializations).IsEqualTo(initialized);
        await Assert.That(first.Sql).IsEqualTo(
            "SELECT \"display_name\" FROM \"cache_rows\" WHERE \"display_name\" = @p0");
        await Assert.That(other.Sql).IsEqualTo("SELECT \"other_name\" FROM \"other_rows\"");
        await Assert.That(second.Sql).IsEqualTo(first.Sql);
        await Assert.That(first.Parameters[0].Value).IsEqualTo("First");
        await Assert.That(second.Parameters[0].Value).IsEqualTo("Second");
        await Assert.That(first.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            SELECT
                "display_name"
            FROM "cache_rows"
            WHERE
                "display_name" = 'First'
            """.ReplaceLineEndings(Environment.NewLine));
    }

    /// <summary>Gets or sets the SharedCacheSeparatesModelsWithTheSameShortName value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SharedCacheSeparatesModelsWithTheSameShortName()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var first = factory.CreateSelect<FirstModels.Row>().Select([row => row.Value]).Build().Sql;
        var second = factory.CreateSelect<SecondModels.Row>().Select([row => row.Value]).Build().Sql;
        var firstSchema = factory.CreateTable<FirstModels.Row>().Column(row => row.Value, ColumnType.Integer).Build().Sql;
        var secondSchema = factory.CreateTable<SecondModels.Row>().Column(row => row.Value, ColumnType.Integer).Build().Sql;

        await Assert.That(first).IsEqualTo("SELECT \"first_value\" FROM \"first_rows\"");
        await Assert.That(second).IsEqualTo("SELECT \"second_value\" FROM \"second_rows\"");
        await Assert.That(firstSchema.Contains("\"first_value\"")).IsTrue();
        await Assert.That(secondSchema.Contains("\"second_value\"")).IsTrue();
        await Assert.That(factory.CreateSelect<FirstModels.Row>().Select([row => row.Value]).Build().Sql).IsEqualTo(first);
        await Assert.That(factory.CreateTable<SecondModels.Row>().Column(row => row.Value, ColumnType.Integer).Build().Sql).IsEqualTo(secondSchema);
    }

    /// <summary>Gets or sets the CachedSchemasStayIsolatedFromOverridesAndDialects value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CachedSchemasStayIsolatedFromOverridesAndDialects()
    {
        var cache = new CountingCache();
        var sqlite = new SqlQueryBuilder(new SqliteDialect(), metadataCache: cache);
        var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), metadataCache: cache);
        static ICreateTableQueryBuilder<CachedRow> Define(SqlQueryBuilder factory) =>
            factory.CreateTable<CachedRow>()
                .Column(row => row.Id, ColumnType.Integer)
                .Column(row => row.Name, ColumnType.Text, nullable: false, length: 100).Default(row => row.Name, "Original")
                .Column(row => row.Data, ColumnType.Binary).Default(row => row.Data, new byte[] { 1, 2 })
                .PrimaryKey(row => row.Id);
        var original = Define(sqlite).Build();
        var initialized = cache.Initializations;
        var bytes = new byte[] { 3, 4 };
        var changed = sqlite.CreateTable<CachedRow>()
            .Column(row => row.Name, ColumnType.Text, length: 20)
            .Column(row => row.Data, ColumnType.Binary)
            .Default(row => row.Name, "Changed").Default(row => row.Data, bytes)
            .PrimaryKey(row => row.Name);
        bytes[0] = 9;
        var modified = changed.Build();
        var unchanged = Define(postgres).Build();
        await Assert.That(initialized > 0).IsTrue();
        await Assert.That(cache.Initializations).IsEqualTo(initialized);
        await Assert.That(modified.Sql.Contains("DEFAULT ('Changed')")).IsTrue();
        await Assert.That(modified.Sql.Contains("DEFAULT (X'0304')")).IsTrue();
        await Assert.That(modified.Sql.Contains("PRIMARY KEY (\"display_name\")")).IsTrue();
        await Assert.That(unchanged.Sql.Contains("\"display_name\" VARCHAR(100) NOT NULL DEFAULT ('Original')")).IsTrue();
        await Assert.That(unchanged.Sql.Contains("DEFAULT (decode('0102', 'hex'))")).IsTrue();
        await Assert.That(unchanged.Sql.Contains("PRIMARY KEY (\"row_id\")")).IsTrue();
        await Assert.That(Define(sqlite).Build().Sql).IsEqualTo(original.Sql);
    }

    /// <summary>Gets or sets the ConcurrentQueriesInitializeModelMetadataOnce value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ConcurrentQueriesInitializeModelMetadataOnce()
    {
        var cache = new CountingCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), metadataCache: cache);
        var queries = await Task.WhenAll(Enumerable.Range(0, 64).Select(id => Task.Run(() =>
            factory.CreateSelect<CachedRow>().Select([row => row.Id])
                .Where(row => row.Id, WhereOperator.Equal, id).Build())));
        await Assert.That(cache.Initializations).IsEqualTo(1);
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(queries[index].Parameters.Count).IsEqualTo(1);
            await Assert.That(queries[index].Parameters[0].Value).IsEqualTo(index);
        }
    }

    /// <summary>Gets or sets the WarmMetadataStillRejectsInvalidSelectorsAndPreservesExceptionTypes value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task WarmMetadataStillRejectsInvalidSelectorsAndPreservesExceptionTypes()
    {
        var cache = new CountingCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), metadataCache: cache);
        factory.CreateSelect<CachedRow>().Select([row => row.Id]).Build();
        await Assert.That(() => factory.CreateSelect<CachedRow>().Select(row => row.Id + 1)).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<CachedRow>().Select([row => row.Ignored])).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<CachedRow>().Select([row => row.Ignored])).Throws<ArgumentException>();
        await Assert.That(factory.CreateSelect<SchemaRow>().Select([row => row.Id]).Build().Sql)
            .IsEqualTo("SELECT \"Id\" FROM \"main\".\"Rows\"");
        await Assert.That(factory.CreateSelect<SchemaRow>().Select([row => row.Id]).Build().Sql)
            .IsEqualTo("SELECT \"Id\" FROM \"main\".\"Rows\"");
    }

    /// <summary>Gets or sets the EveryBuilderPropagatesBuildFailures value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task EveryBuilderPropagatesBuildFailures()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        Func<IBuiltQuery>[] failures =
        [
            () => factory.CreateSelect().Build(),
            () => factory.CreateSelect<CachedRow>().Build(),
            () => ((IInsertReturningQueryBuilder)factory.CreateInsert().Into("Rows")).Build(),
            () => ((IInsertReturningQueryBuilder<CachedRow>)factory.CreateInsert<CachedRow>()).Build(),
            () => ((IUpdateReadyQueryBuilder)factory.CreateUpdate().Table("Rows").Set("Name", "private-value")).Build(),
            () => ((IUpdateReadyQueryBuilder<CachedRow>)factory.CreateUpdate<CachedRow>().Set(row => row.Name, "private-value")).Build(),
            () => ((IDeleteReadyQueryBuilder)factory.CreateDelete().From("Rows")).Build(),
            () => ((IDeleteReadyQueryBuilder<CachedRow>)factory.CreateDelete<CachedRow>()).Build(),
            () => ((ICreateTableReadyQueryBuilder)factory.CreateTable().Table("Rows")).Build(),
            () => factory.CreateTable<CachedRow>().AutoIncrement(row => row.Name).Build(),
        ];
        foreach (var build in failures)
        {
            await Assert.That(build).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Gets or sets the RendererExceptionsArePropagatedUnchanged value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task RendererExceptionsArePropagatedUnchanged()
    {
        var dialect = new FailingLiteralDialect();
        var factory = new SqlQueryBuilder(dialect);
        var builder = factory.CreateTable().Table("Rows").Column("Name", ColumnType.Text)
            .Default("Name", "secret-default");
        NotSupportedException? caught = null;
        try
        {
            builder.Build();
        }
        catch (NotSupportedException error)
        {
            caught = error;
        }

        await Assert.That(ReferenceEquals(caught, dialect.Failure)).IsTrue();
    }

    /// <summary>Gets or sets the FirstModels value.</summary>
    private static class FirstModels
    {
        /// <summary>Gets or sets the Row value.</summary>
        [Table("first_rows")]
        internal sealed class Row
        {
            /// <summary>Gets or sets the Value value.</summary>
            [Column("first_value")]
            public int Value { get; set; }
        }
    }

    /// <summary>Gets or sets the SecondModels value.</summary>
    private static class SecondModels
    {
        /// <summary>Gets or sets the Row value.</summary>
        [Table("second_rows")]
        internal sealed class Row
        {
            /// <summary>Gets or sets the Value value.</summary>
            [Column("second_value")]
            public int Value { get; set; }
        }
    }

    /// <summary>Returns a copy of each cached SQL string.</summary>
    private sealed class CopyingQueryCache : IQueryCache
    {
        private readonly MemoryQueryCache inner = new();

        /// <inheritdoc />
        public CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory)
        {
            var plan = this.inner.GetOrAdd(key, valueFactory);
            return plan with { Sql = new string(plan.Sql.ToCharArray()) };
        }
    }

    /// <summary>Records query-cache lookups and factory results.</summary>
    private sealed class RecordingQueryCache : IQueryCache
    {
        private readonly MemoryQueryCache inner = new();

        /// <summary>Gets the Keys value.</summary>
        internal List<string> Keys { get; } = [];

        /// <summary>Gets the FactoryValues value.</summary>
        internal List<string> FactoryValues { get; } = [];

        /// <summary>Gets or sets the GetOrAdd value.</summary>
        /// <param name="key">The key value.</param>
        /// <param name="valueFactory">The value factory value.</param>
        /// <returns>The operation result.</returns>
        public CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory)
        {
            this.Keys.Add(key);
            return this.inner.GetOrAdd(key, () =>
            {
                var value = valueFactory();
                this.FactoryValues.Add(value.Sql);
                return value;
            });
        }
    }

    /// <summary>Counts SQL initializations across concurrent lookups.</summary>
    private sealed class ConcurrentRecordingQueryCache : IQueryCache
    {
        private readonly MemoryQueryCache inner = new();
        private int initializations;

        /// <summary>Gets the number of SQL initializations.</summary>
        internal int Initializations => Volatile.Read(ref this.initializations);

        /// <inheritdoc />
        public CachedQueryPlan GetOrAdd(string key, Func<CachedQueryPlan> valueFactory)
        {
            return this.inner.GetOrAdd(key, () =>
            {
                Interlocked.Increment(ref this.initializations);
                return valueFactory();
            });
        }
    }

    /// <summary>Gets or sets the CountingCache value.</summary>
    private sealed class CountingCache : IMetadataCache
    {
        private readonly DictionaryMetadataCache inner = new();

        private int initializations;

        /// <summary>Gets the Initializations value.</summary>
        internal int Initializations => Volatile.Read(ref this.initializations);

        /// <summary>Gets or sets the GetOrAdd value.</summary>
        /// <param name="key">The key value.</param>
        /// <param name="valueFactory">The value factory value.</param>
        /// <typeparam name="T">The t type.</typeparam>
        /// <returns>The operation result.</returns>
        public T GetOrAdd<T>(string key, Func<T> valueFactory)
            where T : class
        {
            return this.inner.GetOrAdd(key, () =>
            {
                Interlocked.Increment(ref this.initializations);
                return valueFactory();
            });
        }
    }

    /// <summary>Gets or sets the FailingLiteralDialect value.</summary>
    private sealed class FailingLiteralDialect : ISqlDialect
    {
        private readonly SqliteDialect sqlite = new();

        /// <summary>Gets the AutoIncrementClause value.</summary>
        public string AutoIncrementClause => this.sqlite.AutoIncrementClause;

        /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
        public bool AutoIncrementIncludesPrimaryKey => this.sqlite.AutoIncrementIncludesPrimaryKey;

        /// <summary>Gets the Failure value.</summary>
        internal NotSupportedException Failure { get; } = new("secret-default");

        /// <summary>Gets or sets the QuoteIdentifier value.</summary>
        /// <param name="identifier">The identifier value.</param>
        /// <returns>The operation result.</returns>
        public string QuoteIdentifier(string identifier)
        {
            return this.sqlite.QuoteIdentifier(identifier);
        }

        /// <summary>Gets or sets the GetParameterName value.</summary>
        /// <param name="index">The index value.</param>
        /// <returns>The operation result.</returns>
        public string GetParameterName(int index)
        {
            return this.sqlite.GetParameterName(index);
        }

        /// <summary>Gets or sets the GetColumnType value.</summary>
        /// <param name="type">The type value.</param>
        /// <param name="length">The length value.</param>
        /// <param name="precision">The precision value.</param>
        /// <param name="scale">The scale value.</param>
        /// <returns>The operation result.</returns>
        public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
        {
            return this.sqlite.GetColumnType(type, length, precision, scale);
        }

        /// <summary>Gets or sets the FormatLiteral value.</summary>
        /// <param name="value">The value value.</param>
        /// <returns>The operation result.</returns>
        public string FormatLiteral(object? value)
        {
            throw this.Failure;
        }
    }

    /// <summary>Gets or sets the CachedRow value.</summary>
    [Table("cache_rows")]
    private sealed class CachedRow
    {
        /// <summary>Gets or sets the Id value.</summary>
        [Key]
        [Column("row_id")]
        public int Id { get; set; }

        /// <summary>Gets or sets the Name value.</summary>
        [Required]
        [StringLength(100)]
        [Column("display_name")]
        [DefaultValue("Original")]
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the Data value.</summary>
        [DefaultValue(new byte[] { 1, 2 })]
        public byte[]? Data { get; set; }

        /// <summary>Gets or sets the Ignored value.</summary>
        [NotMapped]
        public object? Ignored { get; set; }
    }

    /// <summary>Gets or sets the OtherRow value.</summary>
    [Table("other_rows")]
    private sealed class OtherRow
    {
        /// <summary>Gets or sets the Name value.</summary>
        [Column("other_name")]
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>Gets or sets the SchemaRow value.</summary>
    [Table("Rows", Schema = "main")]
    private sealed class SchemaRow
    {
        /// <summary>Gets or sets the Id value.</summary>
        public int Id { get; set; }
    }

    /// <summary>A model with dots and both dialect quote characters in its mapping.</summary>
    [Table("Rows\".`part", Schema = "sales\".`archive")]
    private sealed class EscapedSchemaRow
    {
        /// <summary>Gets or sets the identifier.</summary>
        public int Id { get; set; }
    }

    /// <summary>A model in an attached database with the same table name.</summary>
    [Table("Rows", Schema = "archive")]
    private sealed class ArchiveSchemaRow
    {
        /// <summary>Gets or sets the identifier.</summary>
        public int Id { get; set; }
    }

    /// <summary>A model referencing another table in the main database.</summary>
    [Table("Children", Schema = "main")]
    private sealed class MainChildRow
    {
        /// <summary>Gets or sets the parent identifier.</summary>
        public int Id { get; set; }
    }
}
