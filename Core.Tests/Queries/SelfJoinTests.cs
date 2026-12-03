// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using Core.Tests.Models;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Executes a three-level hierarchy using the same model type at each alias.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TypedAliasJoinsTraverseEmployeeHierarchy()
    {
        await using var connection = await CreateEmployeeDatabase();
        await using var command = connection.CreateCommand();
        var query = Queries.CreateSelect<EmployeeJoinRow>()
            .SelectAs<EmployeeJoinRow>("t0", employee => employee.Name)
            .JoinAs<EmployeeJoinRow, EmployeeJoinRow>(
                JoinType.Left,
                "t0",
                "manager",
                (employee, manager) => employee.ManagerId == manager.Id)
            .SelectAs<EmployeeJoinRow>("manager", manager => manager.Name)
            .JoinAs<EmployeeJoinRow, EmployeeJoinRow>(
                JoinType.Left,
                "manager",
                "director",
                (manager, director) => manager.ManagerId == director.Id)
            .SelectAs<EmployeeJoinRow>("director", director => director.Name)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"name\", \"manager\".\"name\", \"director\".\"name\" FROM \"Employees\" AS \"t0\" LEFT JOIN \"Employees\" AS \"manager\" ON \"t0\".\"manager_id\" = \"manager\".\"employee_id\" LEFT JOIN \"Employees\" AS \"director\" ON \"manager\".\"manager_id\" = \"director\".\"employee_id\"");
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add($"{ReadText(reader, 0)}:{ReadText(reader, 1)}:{ReadText(reader, 2)}");
        }

        await Assert.That(string.Join("|", rows.Order(StringComparer.Ordinal)))
            .IsEqualTo("Alice:CEO:null|Bob:CEO:null|CEO:null:null|Carol:Alice:CEO");
    }

    /// <summary>Filters a self-join to one ordered pair per shared manager.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TypedAliasJoinFindsUniquePairs()
    {
        await using var connection = await CreateEmployeeDatabase();
        await using var command = connection.CreateCommand();
        var query = Queries.CreateSelect<EmployeeJoinRow>()
            .JoinAs<EmployeeJoinRow, EmployeeJoinRow>(
                JoinType.Inner,
                "t0",
                "coworker",
                (first, second) => first.ManagerId == second.ManagerId)
            .Where(pair => pair.Left.Id < pair.Right.Id)
            .SelectAs<EmployeeJoinRow>("t0", employee => employee.Name)
            .SelectAs<EmployeeJoinRow>("coworker", employee => employee.Name)
            .Build();

        await Assert.That(query.Sql.EndsWith(
            "WHERE \"t0\".\"employee_id\" < \"coworker\".\"employee_id\"", StringComparison.Ordinal)).IsTrue();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Alice");
        await Assert.That(reader.GetString(1)).IsEqualTo("Bob");
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Supports a date arithmetic comparison in an explicitly aliased join predicate.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TypedAliasJoinComparesConsecutiveDates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE DailySales (event_date TEXT, sales INTEGER);
            INSERT INTO DailySales VALUES
                ('2024-01-01 00:00:00', 10),
                ('2024-01-02 00:00:00', 15),
                ('2024-01-04 00:00:00', 20);
            """;
        await command.ExecuteNonQueryAsync();

        var query = Queries.CreateSelect<DailySalesJoinRow>()
            .JoinAs<DailySalesJoinRow, DailySalesJoinRow>(
                JoinType.Inner,
                "t0",
                "yesterday",
                (today, yesterday) => today.EventDate == yesterday.EventDate.AddDays(1))
            .SelectAs<DailySalesJoinRow>("t0", sale => sale.Sales)
            .SelectAs<DailySalesJoinRow>("yesterday", sale => sale.Sales)
            .Build();

        await Assert.That(query.Parameters[0].Value).IsEqualTo(1d);
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(15);
        await Assert.That(reader.GetInt32(1)).IsEqualTo(10);
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Rebinds date arithmetic parameters when a cached join shape is reused.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task JoinOnCacheRebindsDateArithmeticParameters()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE DailySales (event_date TEXT, sales INTEGER);
            INSERT INTO DailySales VALUES
                ('2024-01-01 00:00:00', 10),
                ('2024-01-02 00:00:00', 15),
                ('2024-01-03 00:00:00', 18);
            """;
        await command.ExecuteNonQueryAsync();

        var factory = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache());
        var offset = 1;
        var first = factory.CreateSelect<DailySalesJoinRow>()
            .JoinAs<DailySalesJoinRow, DailySalesJoinRow>(
                JoinType.Inner,
                "t0",
                "previous",
                (today, previous) => today.EventDate == previous.EventDate.AddDays(offset))
            .SelectAs<DailySalesJoinRow>("t0", sale => sale.Sales)
            .SelectAs<DailySalesJoinRow>("previous", sale => sale.Sales)
            .Build();
        offset = 2;
        var second = factory.CreateSelect<DailySalesJoinRow>()
            .JoinAs<DailySalesJoinRow, DailySalesJoinRow>(
                JoinType.Inner,
                "t0",
                "previous",
                (today, previous) => today.EventDate == previous.EventDate.AddDays(offset))
            .SelectAs<DailySalesJoinRow>("t0", sale => sale.Sales)
            .SelectAs<DailySalesJoinRow>("previous", sale => sale.Sales)
            .Build();

        await Assert.That(first.Parameters[0].Value).IsEqualTo(1d);
        await Assert.That(second.Parameters[0].Value).IsEqualTo(2d);
        SetQuery(command, second);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(18);
        await Assert.That(reader.GetInt32(1)).IsEqualTo(10);
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Supports self-joins with manually specified table and output aliases.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task StringAliasJoinSupportsSelfJoinColumns()
    {
        await using var connection = await CreateEmployeeDatabase();
        await using var command = connection.CreateCommand();
        var query = Queries.CreateSelect()
            .SelectColumn("name", "e", "employee")
            .SelectColumn("name", "m", "manager")
            .From("Employees", "e")
            .Join(JoinType.Left, "Employees", "m", "manager_id", "employee_id", "e")
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"e\".\"name\" AS \"employee\", \"m\".\"name\" AS \"manager\" FROM \"Employees\" AS \"e\" LEFT JOIN \"Employees\" AS \"m\" ON \"e\".\"manager_id\" = \"m\".\"employee_id\"");
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add($"{reader.GetString(0)}:{ReadText(reader, 1)}");
        }

        await Assert.That(string.Join("|", rows.Order(StringComparer.Ordinal)))
            .IsEqualTo("Alice:CEO|Bob:CEO|CEO:null|Carol:Alice");
    }

    /// <summary>Checks aliased joins, date predicates, and UNION wrappers across SQL dialects.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task AliasedJoinAndUnionRenderForSqlitePostgreSqlAndMariaDb()
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MariaDbDialect() })
        {
            var factory = new SqlQueryBuilder(dialect);
            var quote = dialect is MariaDbDialect ? "`" : "\"";
            var join = factory.CreateSelect<DailySalesJoinRow>()
                .JoinAs<DailySalesJoinRow, DailySalesJoinRow>(
                    JoinType.Inner,
                    "t0",
                    "previous",
                    (today, previous) => today.EventDate == previous.EventDate.AddDays(1))
                .SelectAs<DailySalesJoinRow>("t0", sale => sale.Sales)
                .Build();
            var dateAdd = dialect switch
            {
                SqliteDialect => $"datetime({quote}previous{quote}.{quote}event_date{quote}, printf('%+.17g days', @p0))",
                PostgreSqlDialect => $"{quote}previous{quote}.{quote}event_date{quote} + (@p0 * INTERVAL '1 day')",
                MariaDbDialect => $"DATE_ADD({quote}previous{quote}.{quote}event_date{quote}, INTERVAL @p0 DAY)",
                _ => throw new InvalidOperationException("Unexpected test dialect."),
            };
            await Assert.That(join.Sql).Contains(
                $"ON ({quote}t0{quote}.{quote}event_date{quote} = ({dateAdd}))");
            await Assert.That(join.Sql).Contains(
                $"INNER JOIN {quote}DailySales{quote} AS {quote}previous{quote}");

            var union = factory.CreateSelect().Select("Name").From("Users")
                .UnionAll(branch => branch.Select("Name").From("Archive").OrderBy("Name").Limit(5))
                .Build();
            await Assert.That(union.Sql).Contains(
                $"UNION ALL SELECT * FROM (SELECT {quote}Name{quote} FROM {quote}Archive{quote} ORDER BY {quote}Name{quote} ASC LIMIT @p0) AS {quote}__union{quote}");
        }
    }

    private static async Task<SqliteConnection> CreateEmployeeDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Employees (employee_id INTEGER, name TEXT, manager_id INTEGER);
            INSERT INTO Employees VALUES
                (1, 'CEO', NULL),
                (2, 'Alice', 1),
                (3, 'Bob', 1),
                (4, 'Carol', 2);
            """;
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private static string ReadText(SqliteDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? "null" : reader.GetString(ordinal);
}
