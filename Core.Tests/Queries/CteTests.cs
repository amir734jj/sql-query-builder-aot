// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using Core.Tests.Models;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Executes a recursive employee hierarchy and preserves CTE parameter order.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RecursiveCteExecutesWithAnchorRecursiveAndOuterParameters()
    {
        await using var connection = await CreateEmployeeDatabase();
        await using var command = connection.CreateCommand();
        var query = Queries.CreateSelect()
            .WithRecursive("EmployeeTree", ConfigureEmployeeTree)
            .SelectColumn("employee_id", "tree")
            .SelectColumn("name", "tree")
            .From("EmployeeTree", "tree")
            .Where("name", WhereOperator.Like, "A%")
            .Build();

        await Assert.That(query.Sql).StartsWith("WITH RECURSIVE \"EmployeeTree\" AS (");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("0,4,A%");
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
        await Assert.That(reader.GetString(1)).IsEqualTo("Alice");
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Uses a recursive CTE as the source of a typed SELECT.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TypedSelectCanUseRecursiveCteAsSource()
    {
        await using var connection = await CreateEmployeeDatabase();
        await using var command = connection.CreateCommand();
        var query = Queries.CreateSelect<EmployeeJoinRow>()
            .WithRecursive("EmployeeTree", ConfigureEmployeeTree)
            .FromCte("EmployeeTree")
            .Select([employee => employee.Id, employee => employee.Name])
            .Build();

        await Assert.That(query.Sql).Contains("FROM \"EmployeeTree\" AS \"t0\"");
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids.Order())).IsEqualTo("1,2,3,4");
    }

    /// <summary>Rebinds parameters in CTE definitions when the cached query shape is reused.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CachedRecursiveCteRebindsParametersInSqlOrder()
    {
        await using var connection = await CreateEmployeeDatabase();
        await using var command = connection.CreateCommand();
        var factory = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache());
        var minimumRootId = 0;
        var namePattern = "A%";

        IBuiltQuery BuildQuery()
            => factory.CreateSelect()
                .WithRecursive("EmployeeTree", cte => cte
                    .Select("employee_id", "name", "manager_id")
                    .From("Employees")
                    .Where("manager_id", WhereOperator.IsNull)
                    .Where("employee_id", WhereOperator.GreaterThan, minimumRootId)
                    .UnionAll(step => step
                        .SelectColumn("employee_id", "employee")
                        .SelectColumn("name", "employee")
                        .SelectColumn("manager_id", "employee")
                        .From("Employees", "employee")
                        .Join(
                            JoinType.Inner,
                            "EmployeeTree",
                            "parent",
                            "manager_id",
                            "employee_id",
                            "employee")
                        .Where("employee_id", WhereOperator.LessThanOrEqual, 4)))
                .SelectColumn("employee_id", "tree")
                .SelectColumn("name", "tree")
                .From("EmployeeTree", "tree")
                .Where("name", WhereOperator.Like, namePattern)
                .Build();

        var first = BuildQuery();
        minimumRootId = -1;
        namePattern = "Carol%";
        var second = BuildQuery();

        await Assert.That(string.Join(",", first.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("0,4,A%");
        await Assert.That(string.Join(",", second.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("-1,4,Carol%");
        SetQuery(command, second);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(4);
        await Assert.That(reader.GetString(1)).IsEqualTo("Carol");
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Renders ordinary and recursive CTEs with each built-in dialect's identifier quoting.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CtesRenderForSqlitePostgreSqlAndMariaDb()
    {
        foreach (var dialect in new ISqlDialect[]
        {
            new SqliteDialect(),
            new PostgreSqlDialect(),
            new MySqlDialect(),
            new MariaDbDialect(),
        })
        {
            var factory = new SqlQueryBuilder(dialect);
            var quote = dialect is MySqlDialect or MariaDbDialect ? "`" : "\"";
            var ordinary = factory.CreateSelect()
                .With("RootEmployees", cte => cte.Select("employee_id").From("Employees"))
                .Select("employee_id")
                .From("RootEmployees")
                .Build();
            await Assert.That(ordinary.Sql).StartsWith($"WITH {quote}RootEmployees{quote} AS (");

            var recursive = factory.CreateSelect()
                .WithRecursive("EmployeeTree", ConfigureEmployeeTree)
                .Select("employee_id")
                .From("EmployeeTree")
                .Build();
            await Assert.That(recursive.Sql).StartsWith($"WITH RECURSIVE {quote}EmployeeTree{quote} AS (");
        }
    }

    /// <summary>Rejects recursive CTEs without a UNION branch.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RecursiveCteRequiresARecursiveUnionBranch()
    {
        var query = Queries.CreateSelect()
            .WithRecursive("InvalidTree", cte => cte.Select("employee_id").From("Employees"))
            .Select("employee_id")
            .From("InvalidTree");
        await Assert.That(() => query.Build()).Throws<InvalidOperationException>();
    }

    private static void ConfigureEmployeeTree(ISelectQueryBuilder cte)
    {
        cte.Select("employee_id", "name", "manager_id")
            .From("Employees")
            .Where("manager_id", WhereOperator.IsNull)
            .Where("employee_id", WhereOperator.GreaterThan, 0)
            .UnionAll(step => step
                .SelectColumn("employee_id", "employee")
                .SelectColumn("name", "employee")
                .SelectColumn("manager_id", "employee")
                .From("Employees", "employee")
                .Join(
                    JoinType.Inner,
                    "EmployeeTree",
                    "parent",
                    "manager_id",
                    "employee_id",
                    "employee")
                .Where("employee_id", WhereOperator.LessThanOrEqual, 4));
    }
}
