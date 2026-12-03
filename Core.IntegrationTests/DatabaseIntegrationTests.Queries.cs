// This file is part of SqlQueryBuilderAot.

namespace Core.IntegrationTests;

using System.Data.Common;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

public sealed partial class DatabaseIntegrationTests
{
    /// <summary>Executes parameterized inserts, filtered updates, and filtered deletes.</summary>
    /// <param name="database">The database engine to execute against.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("sqlite", Categories = ["sqlite"])]
    [Arguments("postgres", Categories = ["postgres"])]
    [Arguments("mariadb", Categories = ["mariadb"])]
    public Task CrudPreservesValuesAndOnlyChangesMatchingRows(string database)
        => WithRowsAsync(database, async (connection, factory, table) =>
        {
            const string insertedName = "D'Angelo @p0";
            var inserted = await ExecuteAsync(
                connection,
                factory.CreateInsert().Into(table)
                    .Value("id", 5).Value("name", insertedName).Value("category_id", null).Build());
            await Assert.That(inserted).IsEqualTo(1);
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table)
                    .Where("name", WhereOperator.Equal, insertedName).Build(),
                (5, insertedName));

            var updated = await ExecuteAsync(
                connection,
                factory.CreateUpdate().Table(table).Set("name", "Updated ' @p0").Set("category_id", 20)
                    .Where("id", WhereOperator.Equal, 5).Build());
            await Assert.That(updated).IsEqualTo(1);
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table).OrderBy("id").Build(),
                (1, "Ada"),
                (2, "Grace"),
                (3, "O'Brien @p0"),
                (4, "Linus"),
                (5, "Updated ' @p0"));

            var deleted = await ExecuteAsync(
                connection,
                factory.CreateDelete().From(table).Where("category_id", WhereOperator.Equal, 20).Build());
            await Assert.That(deleted).IsEqualTo(2);
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table).OrderBy("id").Build(),
                (1, "Ada"),
                (3, "O'Brien @p0"),
                (4, "Linus"));
        });

    /// <summary>Executes inner and left joins, including unmatched and null foreign keys.</summary>
    /// <param name="database">The database engine to execute against.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("sqlite", Categories = ["sqlite"])]
    [Arguments("postgres", Categories = ["postgres"])]
    [Arguments("mariadb", Categories = ["mariadb"])]
    public Task JoinsMatchKeysAndPreserveUnmatchedLeftRows(string database)
        => WithRowsAsync(database, async (connection, factory, table) =>
        {
            var categories = table + "_categories";
            await ExecuteAsync(
                connection,
                factory.CreateTable().Table(categories)
                    .Column("id", ColumnType.Integer).Column("name", ColumnType.Text, nullable: false)
                    .PrimaryKey("id").Build());
            try
            {
                await ExecuteAsync(
                    connection,
                    factory.CreateInsert().Into(categories).Columns("id", "name")
                        .Values(10, "Engineering").Values(30, "Unused").Build());

                var inner = factory.CreateSelect().SelectColumn("id", "r").SelectColumn("name", "c")
                    .From(table, "r").Join(JoinType.Inner, categories, "c", "category_id", "id")
                    .OrderBy("id").Build();
                await AssertRowsAsync(connection, inner, (1, "Engineering"), (4, "Engineering"));

                var left = factory.CreateSelect().SelectColumn("id", "r").SelectColumn("name", "c")
                    .From(table, "r").Join(JoinType.Left, categories, "c", "category_id", "id")
                    .OrderBy("id").Build();
                await AssertRowsAsync(connection, left, (1, "Engineering"), (2, null), (3, null), (4, "Engineering"));
            }
            finally
            {
                await ExecuteAsync(connection, factory.CreateDropTable().Table(categories).IfExists().Build());
            }
        });

    /// <summary>Executes ascending and descending pages and empty-page boundaries.</summary>
    /// <param name="database">The database engine to execute against.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("sqlite", Categories = ["sqlite"])]
    [Arguments("postgres", Categories = ["postgres"])]
    [Arguments("mariadb", Categories = ["mariadb"])]
    public Task OrderingAndPaginationReturnExactPages(string database)
        => WithRowsAsync(database, async (connection, factory, table) =>
        {
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table)
                    .OrderBy("id").Limit(2).Offset(1).Build(),
                (2, "Grace"),
                (3, "O'Brien @p0"));
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table)
                    .OrderByDescending("id").Limit(2).Offset(1).Build(),
                (3, "O'Brien @p0"),
                (2, "Grace"));
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table).OrderBy("id").Limit(0).Build());
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table).OrderBy("id").Limit(2).Offset(4).Build());
        });

    /// <summary>Executes null comparisons alongside bound parameters and writes SQL NULL.</summary>
    /// <param name="database">The database engine to execute against.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("sqlite", Categories = ["sqlite"])]
    [Arguments("postgres", Categories = ["postgres"])]
    [Arguments("mariadb", Categories = ["mariadb"])]
    public Task NullPredicatesAndAssignmentsUseDatabaseNulls(string database)
        => WithRowsAsync(database, async (connection, factory, table) =>
        {
            foreach (var value in new object?[] { null, DBNull.Value })
            {
                await AssertRowsAsync(
                    connection,
                    factory.CreateSelect().Select("id", "name").From(table)
                        .Where("category_id", WhereOperator.Equal, value)
                        .Where("id", WhereOperator.GreaterThanOrEqual, 2).OrderBy("id").Build(),
                    (3, "O'Brien @p0"));
                await AssertRowsAsync(
                    connection,
                    factory.CreateSelect().Select("id", "name").From(table)
                        .Where("category_id", WhereOperator.NotEqual, value)
                        .Where("id", WhereOperator.GreaterThanOrEqual, 2).OrderBy("id").Build(),
                    (2, "Grace"),
                    (4, "Linus"));
            }

            var updated = await ExecuteAsync(
                connection,
                factory.CreateUpdate().Table(table).Set("category_id", null)
                    .Where("id", WhereOperator.Equal, 1).Build());
            await Assert.That(updated).IsEqualTo(1);
            await AssertRowsAsync(
                connection,
                factory.CreateSelect().Select("id", "name").From(table)
                    .Where("category_id", WhereOperator.IsNull).OrderBy("id").Build(),
                (1, "Ada"),
                (3, "O'Brien @p0"));
        });

    private static async Task WithRowsAsync(
        string database,
        Func<DbConnection, SqlQueryBuilder, string, Task> test)
    {
        var configuration = CreateDatabase(database);
        await using var connection = configuration.Connection;
        await connection.OpenAsync();
        var factory = new SqlQueryBuilder(configuration.Dialect);
        var table = "integration_" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(
            connection,
            factory.CreateTable().Table(table)
                .Column("id", ColumnType.Integer)
                .Column("name", ColumnType.Text, nullable: false)
                .Column("category_id", ColumnType.Integer)
                .PrimaryKey("id").Build());
        try
        {
            var inserted = await ExecuteAsync(
                connection,
                factory.CreateInsert().Into(table).Columns("id", "name", "category_id")
                    .Values(3, "O'Brien @p0", null).Values(1, "Ada", 10)
                    .Values(4, "Linus", 10).Values(2, "Grace", 20).Build());
            await Assert.That(inserted).IsEqualTo(4);
            await test(connection, factory, table);
        }
        finally
        {
            await ExecuteAsync(connection, factory.CreateDropTable().Table(table).IfExists().Build());
        }
    }

    private static (DbConnection Connection, ISqlDialect Dialect) CreateDatabase(string database)
        => database switch
        {
            "sqlite" => (new SqliteConnection("Data Source=:memory:"), new SqliteDialect()),
            "postgres" => (new NpgsqlConnection(
                "Host=localhost;Port=55432;Database=query_builder;Username=query_builder;Password=query_builder"), new PostgreSqlDialect()),
            "mariadb" => (new MySqlConnection(
                "Server=localhost;Port=3307;Database=query_builder;User ID=query_builder;Password=query_builder"), new MariaDbDialect()),
            _ => throw new ArgumentOutOfRangeException(nameof(database), database, "Unknown database engine."),
        };

    private static async Task AssertRowsAsync(
        DbConnection connection,
        IBuiltQuery query,
        params (int Id, string? Name)[] expected)
    {
        await using var command = connection.CreateCommand();
        SetCommand(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        foreach (var row in expected)
        {
            await Assert.That(await reader.ReadAsync()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(row.Id);
            if (row.Name is null)
            {
                await Assert.That(await reader.IsDBNullAsync(1)).IsTrue();
            }
            else
            {
                await Assert.That(reader.GetString(1)).IsEqualTo(row.Name);
            }
        }

        await Assert.That(await reader.ReadAsync()).IsFalse();
    }
}
