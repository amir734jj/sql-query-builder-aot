// This file is part of SqlQueryBuilderAot.

namespace Core.IntegrationTests;

using System.Data.Common;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

/// <summary>Runs the generated SQL against real SQLite, PostgreSQL, and MariaDB databases.</summary>
public sealed class DatabaseIntegrationTests
{
    /// <summary>Executes a query against an SQLite in-memory database.</summary>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    public async Task SqliteExecutesARealSelectQuery()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await ExecuteSelectAsync(connection, new SqliteDialect());
    }

    /// <summary>Executes a query against the PostgreSQL Docker container.</summary>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    public async Task PostgreSqlExecutesARealSelectQuery()
    {
        await using var connection = new NpgsqlConnection(
            "Host=localhost;Port=55432;Database=query_builder;Username=query_builder;Password=query_builder");
        await ExecuteSelectAsync(connection, new PostgreSqlDialect());
    }

    /// <summary>Executes a query against the MariaDB Docker container.</summary>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    public async Task MariaDbExecutesARealSelectQuery()
    {
        await using var connection = new MySqlConnection(
            "Server=localhost;Port=3307;Database=query_builder;User ID=query_builder;Password=query_builder");
        await ExecuteSelectAsync(connection, new MariaDbDialect());
    }

    private static async Task ExecuteSelectAsync(
        DbConnection connection,
        ISqlDialect dialect)
    {
        await connection.OpenAsync();

        var factory = new SqlQueryBuilder(
            dialect,
            new MemoryQueryCache(),
            new DictionaryMetadataCache());

        var dropTable = "integration_drop_" + Guid.NewGuid().ToString("N");
        var dropIndex = "ix_" + dropTable;
        await ExecuteAsync(connection, factory.CreateTable().Table(dropTable).Column("id", ColumnType.Integer).Build());
        await ExecuteAsync(connection, factory.CreateIndex(dropIndex).Table(dropTable).Column("id").Build());
        var dropIndexQuery = factory.CreateDropIndex(dropIndex).Table(dropTable).IfExists().Build();
        await ExecuteAsync(connection, dropIndexQuery);
        await ExecuteAsync(connection, dropIndexQuery);
        var dropTableQuery = factory.CreateDropTable().Table(dropTable).IfExists().Build();
        await ExecuteAsync(connection, dropTableQuery);
        await ExecuteAsync(connection, dropTableQuery);

        await ExecuteAsync(
            connection,
            factory.CreateTable()
                .Table("integration_rows")
                .IfNotExists()
                .Column("id", ColumnType.Integer)
                .Column("name", ColumnType.Text, nullable: false)
                .PrimaryKey("id")
                .Build());
        var index = factory.CreateIndex("ix_integration_rows_id")
            .Table("integration_rows")
            .IfNotExists()
            .Column("id", SortDirection.Descending);
        if (dialect is SqliteDialect or PostgreSqlDialect)
        {
            index.Where("id", WhereOperator.GreaterThan, 0);
        }

        await ExecuteAsync(connection, index.Build());
        await ExecuteAsync(connection, index.Build());
        await ExecuteAsync(
            connection,
            factory.CreateDelete()
                .From("integration_rows")
                .Where("id", WhereOperator.Equal, 7)
                .Build());

        var insert = factory.CreateInsert()
            .Into("integration_rows")
            .Value("id", 7)
            .Value("name", "Ada")
            .Build();
        await ExecuteAsync(connection, insert);

        var query = factory.CreateSelect()
            .Select("id", "name")
            .From("integration_rows")
            .Where("name", WhereOperator.Equal, "Ada")
            .Build();
        await using var command = connection.CreateCommand();
        SetCommand(command, query);

        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(7);
        await Assert.That(reader.GetString(1)).IsEqualTo("Ada");
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    private static async Task ExecuteAsync(DbConnection connection, IBuiltQuery query)
    {
        await using var command = connection.CreateCommand();
        SetCommand(command, query);
        await command.ExecuteNonQueryAsync();
    }

    private static void SetCommand(DbCommand command, IBuiltQuery query)
    {
        command.CommandText = query.Sql;
        foreach (var parameter in query.Parameters)
        {
            AddParameter(command, parameter.Name, parameter.Value);
        }
    }

    private static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
