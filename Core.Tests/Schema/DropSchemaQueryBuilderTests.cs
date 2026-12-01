// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Schema;

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Dialects;

/// <summary>Checks DROP TABLE and DROP INDEX statements.</summary>
public sealed class DropSchemaQueryBuilderTests
{
    /// <summary>Checks literal and mapped DROP targets cannot be replaced.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SingleUseDropTargetsRejectReplacement()
    {
        var factory = new SqlQueryBuilder(new MySqlDialect());
        var table = factory.CreateDropTable();
        var configuredTable = table.Table("Rows");
        await Assert.That(() => table.Table("Other")).Throws<InvalidOperationException>();
        await Assert.That(configuredTable.Build().Sql).IsEqualTo("DROP TABLE `Rows`");
        var index = factory.CreateDropIndex("ix").Table("Rows");
        await Assert.That(() => index.Table("Other")).Throws<InvalidOperationException>();
        await Assert.That(index.Build().Sql).IsEqualTo("DROP INDEX `ix` ON `Rows`");
        var mapped = factory.CreateDropIndex<DropRow>("ix", table: "Chosen", schema: "custom");
        await Assert.That(() => mapped.Table("Other")).Throws<InvalidOperationException>();
        await Assert.That(mapped.Build().Sql).IsEqualTo("DROP INDEX `ix` ON `custom`.`Chosen`");
    }

    /// <summary>Checks dialect syntax, mappings, identifier quoting, and caching.</summary>
    /// <param name="database">The dialect.</param>
    /// <param name="cached">Whether caching is enabled.</param>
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
    public async Task DropsRespectDialectAndMappings(string database, bool cached)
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
        var schema = dialect.QuoteIdentifier("archive\"`");
        var table = schema + "." + dialect.QuoteIdentifier("Rows\"`");
        var index = dialect.QuoteIdentifier("ix\"`");
        var expectedIndex = database is "mysql" or "mariadb"
            ? $"DROP INDEX {index} ON {table}"
            : $"DROP INDEX {schema}.{index}";
        var dropTable = factory.CreateDropTable<DropRow>().Build();
        await Assert.That(dropTable.Sql).IsEqualTo($"DROP TABLE {table}");
        await Assert.That(dropTable.Parameters.Count).IsEqualTo(0);
        await Assert.That(factory.CreateDropTable().Table("Rows\"`", "archive\"`").IfExists().Build().Sql)
            .IsEqualTo($"DROP TABLE IF EXISTS {table}");
        await Assert.That(factory.CreateDropIndex<DropRow>("ix\"`").Build().Sql).IsEqualTo(expectedIndex);
        await Assert.That(factory.CreateDropIndex("ix\"`").Table("Rows\"`", "archive\"`").Build().Sql).IsEqualTo(expectedIndex);
        await Assert.That(factory.CreateDropIndex<DropRow>("ix\"`", table: "Other", schema: "other").Build().Sql)
            .IsNotEqualTo(expectedIndex);
        await Assert.That(factory.CreateDropIndex<DropRow>("ix\"`").Build().Sql).IsEqualTo(expectedIndex);
        await Assert.That(factory.CreateDropTable<DropRow>(table: "Other", schema: "other").Build().Sql)
            .IsEqualTo($"DROP TABLE {dialect.QuoteIdentifier("other")}.{dialect.QuoteIdentifier("Other")}");
        if (database != "mysql")
        {
            var conditional = database == "mariadb"
                ? $"DROP INDEX IF EXISTS {index} ON {table}"
                : $"DROP INDEX IF EXISTS {schema}.{index}";
            await Assert.That(factory.CreateDropIndex<DropRow>("ix\"`").IfExists().Build().Sql).IsEqualTo(conditional);
        }
    }

    /// <summary>Checks invalid definitions and unsupported MySQL options.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task InvalidDropsFailExplicitly()
    {
        var sqlite = new SqlQueryBuilder(new SqliteDialect());
        var mysql = new SqlQueryBuilder(new MySqlDialect());
        var mariadb = new SqlQueryBuilder(new MariaDbDialect());
        await Assert.That(() => ((IDropTableReadyQueryBuilder)sqlite.CreateDropTable()).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => sqlite.CreateDropTable().Table(" ")).Throws<ArgumentException>();
        await Assert.That(() => sqlite.CreateDropIndex(" ")).Throws<ArgumentException>();
        await Assert.That(() => sqlite.CreateDropIndex("ix", "a").Table("T", "b").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => mysql.CreateDropIndex("ix").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => mariadb.CreateDropIndex("ix").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => mysql.CreateDropIndex("ix").Table("T").IfExists().Build()).Throws<NotSupportedException>();
        await Assert.That(mysql.CreateDropIndex("ix", "db").Table("T").Build().Sql)
            .IsEqualTo("DROP INDEX `ix` ON `db`.`T`");
    }

    /// <summary>Executes schema-qualified drops against an attached SQLite database.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SqliteDropsOnlyTheSelectedObjects()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "ATTACH DATABASE ':memory:' AS archive; CREATE TABLE main.Rows (Id INTEGER); CREATE TABLE archive.Rows (Id INTEGER);"
            + " CREATE INDEX main.ix ON Rows (Id); CREATE INDEX archive.ix ON Rows (Id);";
        await command.ExecuteNonQueryAsync();
        var builder = factory.CreateDropIndex("ix", "archive");
        var dropIndex = builder.Build();
        builder.IfExists();
        await Assert.That(dropIndex.Sql).IsEqualTo("DROP INDEX \"archive\".\"ix\"");
        command.CommandText = dropIndex.Sql;
        await command.ExecuteNonQueryAsync();
        command.CommandText = "SELECT count(*) FROM main.sqlite_master WHERE type = 'index' AND name = 'ix'";
        await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo(1L);
        command.CommandText = factory.CreateDropIndex("ix", "archive").IfExists().Build().Sql;
        await command.ExecuteNonQueryAsync();
        command.CommandText = factory.CreateDropTable().Table("Rows", "archive").IfExists().Build().Sql;
        await command.ExecuteNonQueryAsync();
        await command.ExecuteNonQueryAsync();
        command.CommandText = "SELECT count(*) FROM main.sqlite_master WHERE type = 'table' AND name = 'Rows'";
        await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo(1L);
    }

    [Table("Rows\"`", Schema = "archive\"`")]
    private sealed class DropRow
    {
        public int Id { get; set; }
    }
}
