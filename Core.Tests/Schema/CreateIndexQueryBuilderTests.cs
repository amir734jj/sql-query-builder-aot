// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Schema;

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;

/// <summary>Checks CREATE INDEX rendering and execution.</summary>
public sealed class CreateIndexQueryBuilderTests
{
    /// <summary>Checks repeated targets cannot redirect an index definition.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SingleUseIndexTargetRejectsReplacement()
    {
        var builder = new SqlQueryBuilder(new SqliteDialect()).CreateIndex("ix").Table("Rows").Column("Id");
        await Assert.That(() => builder.Table("Other")).Throws<InvalidOperationException>();
        await Assert.That(builder.Build().Sql).IsEqualTo("CREATE INDEX \"ix\" ON \"Rows\" (\"Id\" ASC)");
    }

    /// <summary>Renders mapped and literal names across supported dialects and caches.</summary>
    /// <param name="database">The dialect.</param>
    /// <param name="cached">Whether SQL caching is enabled.</param>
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
    public async Task IndexNamesColumnsAndSortDirectionsAreRendered(string database, bool cached)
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
        Func<string, string> q = dialect.QuoteIdentifier;
        var target = database == "sqlite" ? q("Rows") : q("archive") + "." + q("Rows");
        var index = database == "sqlite" ? q("archive") + "." + q("ix\"name") : q("ix\"name");
        var expected = $"CREATE UNIQUE INDEX {index} ON {target} ({q("display")} DESC, {q("Id")} ASC)";
        var query = factory.CreateIndex<IndexRow>("ix\"name")
            .Column(row => row.Name, SortDirection.Descending).Column(row => row.Id).Unique().Build();
        await Assert.That(query.Sql).IsEqualTo(expected);
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
        await Assert.That(factory.CreateIndex("ix\"name").Table("Rows", "archive")
            .Column("display", SortDirection.Descending).Column("Id").Unique().Build().Sql).IsEqualTo(expected);
        await Assert.That(factory.CreateIndex<IndexRow>("ix\"name", "Other", "another")
            .Column(row => row.Name).Build().Sql).IsNotEqualTo(expected);
        await Assert.That(factory.CreateIndex<IndexRow>("ix\"name")
            .Column(row => row.Name, SortDirection.Descending).Column(row => row.Id).Unique().Build().Sql).IsEqualTo(expected);
    }

    /// <summary>Executes a unique partial index in an attached SQLite database.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SqlitePartialIndexExecutesAndEnforcesItsFilter()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var builder = factory.CreateIndex<IndexRow>("ix_name").IfNotExists().Unique()
            .Column(row => row.Name, SortDirection.Descending)
            .Where(row => row.Name, WhereOperator.NotEqual, "O'Brien")
            .Where(row => row.Id, WhereOperator.GreaterThan, 0);
        var query = builder.Build();
        await Assert.That(query.Sql).IsEqualTo(
            "CREATE UNIQUE INDEX IF NOT EXISTS \"archive\".\"ix_name\" ON \"Rows\" (\"display\" DESC) WHERE \"display\" <> 'O''Brien' AND \"Id\" > 0");
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "ATTACH DATABASE ':memory:' AS archive; CREATE TABLE archive.Rows (Id INTEGER, display TEXT);";
        await command.ExecuteNonQueryAsync();
        command.CommandText = query.Sql;
        await command.ExecuteNonQueryAsync();
        await command.ExecuteNonQueryAsync();
        command.CommandText = "INSERT INTO archive.Rows VALUES (1, 'O''Brien'), (2, 'O''Brien'), (0, 'Ada'), (1, 'Ada')";
        await command.ExecuteNonQueryAsync();
        command.CommandText = "INSERT INTO archive.Rows VALUES (2, 'Ada')";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        builder.OrWhere(row => row.Id, WhereOperator.Equal, 9);
        await Assert.That(query.Sql.Contains(" OR ")).IsFalse();
    }

    /// <summary>Checks predicate literals, cache isolation, and unsupported features.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PartialPredicatesAndDialectLimitationsAreExplicit()
    {
        var cache = new MemoryQueryCache();
        var metadata = new DictionaryMetadataCache();
        var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), cache, metadata);
        var first = postgres.CreateIndex("ix").Table("T").Column("A")
            .Where("A", WhereOperator.In, new[] { 1, 2 }).OrWhere("B", WhereOperator.IsNull).Build();
        var second = postgres.CreateIndex("ix").Table("T").Column("A")
            .Where("A", WhereOperator.In, new[] { 1, 3 }).OrWhere("B", WhereOperator.IsNull).Build();
        await Assert.That(first.Sql).IsEqualTo("CREATE INDEX \"ix\" ON \"T\" (\"A\" ASC) WHERE \"A\" IN (1, 2) OR \"B\" IS NULL");
        await Assert.That(second.Sql).IsEqualTo("CREATE INDEX \"ix\" ON \"T\" (\"A\" ASC) WHERE \"A\" IN (1, 3) OR \"B\" IS NULL");
        await Assert.That(postgres.CreateIndex("ix").Table("T").Column("A")
            .Where("A", WhereOperator.In, new[] { 1, 2 }).OrWhere("B", WhereOperator.IsNull).Build().Sql).IsEqualTo(first.Sql);
        await Assert.That(postgres.CreateIndex("ix").Table("T").Column("A").IfNotExists()
            .Where("A", WhereOperator.Between, 1, 5).Build().Sql)
            .IsEqualTo("CREATE INDEX IF NOT EXISTS \"ix\" ON \"T\" (\"A\" ASC) WHERE \"A\" BETWEEN 1 AND 5");
        var mysql = new SqlQueryBuilder(new MySqlDialect(), cache, metadata);
        var mariadb = new SqlQueryBuilder(new MariaDbDialect(), cache, metadata);
        await Assert.That(() => mysql.CreateIndex("ix").Table("T").Column("A").IfNotExists().Build()).Throws<NotSupportedException>();
        await Assert.That(mariadb.CreateIndex("ix").Table("T").Column("A").IfNotExists().Build().Sql)
            .IsEqualTo("CREATE INDEX IF NOT EXISTS `ix` ON `T` (`A` ASC)");
        await Assert.That(() => mysql.CreateIndex("ix").Table("T").Column("A").Where("A", WhereOperator.Equal, 1).Build()).Throws<NotSupportedException>();
        await Assert.That(() => mariadb.CreateIndex("ix").Table("T").Column("A").Where("A", WhereOperator.Equal, 1).Build()).Throws<NotSupportedException>();
    }

    /// <summary>Checks invalid definitions without mutating existing columns.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task InvalidIndexDefinitionsAreRejected()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        await Assert.That(() => factory.CreateIndex(" ")).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateIndex("ix").Column("A").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => factory.CreateIndex("ix").Table("T").Build()).Throws<InvalidOperationException>();
        var index = factory.CreateIndex("ix").Table("T").Column("A");
        await Assert.That(() => index.Column("a")).Throws<ArgumentException>();
        await Assert.That(() => index.Column("B", (SortDirection)99)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Where("A", WhereOperator.In, Array.Empty<int>())).Throws<ArgumentException>();
        await Assert.That(index.Build().Sql).IsEqualTo("CREATE INDEX \"ix\" ON \"T\" (\"A\" ASC)");
        await Assert.That(() => factory.CreateIndex<IndexRow>("ix").Column(row => row.Name.Length)).Throws<ArgumentException>();
    }

    /// <summary>Checks that mutable literal values are snapshotted when added.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PartialIndexSnapshotsMutableValues()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var bytes = new byte[] { 1, 2 };
        var values = new[] { 3, 4 };
        var index = factory.CreateIndex("ix").Table("T").Column("A")
            .Where("Data", WhereOperator.Equal, bytes).Where("A", WhereOperator.In, values);
        bytes[0] = 9;
        values[0] = 9;
        await Assert.That(index.Build().Sql).IsEqualTo(
            "CREATE INDEX \"ix\" ON \"T\" (\"A\" ASC) WHERE \"Data\" = X'0102' AND \"A\" IN (3, 4)");
    }

    [Table("Rows", Schema = "archive")]
    private sealed class IndexRow
    {
        public int Id { get; set; }

        [Column("display")]
        public string Name { get; set; } = string.Empty;
    }
}
