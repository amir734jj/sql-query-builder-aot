// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using Core.Tests.Models;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Rendering.Plans;

/// <summary>Gets or sets the SqlQueryBuilderTests value.</summary>
public sealed partial class SqlQueryBuilderTests
{
    private static readonly SqlQueryBuilder Queries =
        new(new SqliteDialect());

    /// <summary>Checks mapped GUID filters and ordering use the mapped columns and parameter values.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task GuidColumnsSupportTypedFiltersAndOrdering()
    {
        var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var parentId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var query = Queries.CreateSelect<GuidFilterRow>()
            .Select([row => row.Id])
            .Where(row => row.Id, WhereOperator.Equal, id)
            .AndWhere(row => row.ParentId, WhereOperator.Equal, parentId)
            .OrderBy(row => row.Id)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"row_id\" FROM \"guid_rows\" WHERE \"row_id\" = @p0 AND \"parent_id\" = @p1 ORDER BY \"row_id\" ASC");
        await Assert.That(query.Parameters[0].Value).IsEqualTo(id);
        await Assert.That(query.Parameters[1].Value).IsEqualTo(parentId);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE guid_rows (row_id TEXT, parent_id TEXT);
            INSERT INTO guid_rows VALUES ('11111111-1111-1111-1111-111111111111', '22222222-2222-2222-2222-222222222222');
            """;
        await command.ExecuteNonQueryAsync();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetGuid(0)).IsEqualTo(id);
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Checks GUID equality operators can correlate typed subqueries.</summary>
    /// <param name="reversed">Whether the joined property appears first.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuidColumnsSupportJoinSubqueryCorrelation(bool reversed)
    {
        Expression<Func<GuidFilterRow, UserRoleRow, bool>> on = reversed
            ? (row, joined) => joined.UserId == row.Id
            : (row, joined) => row.Id == joined.UserId;
        var query = Queries.CreateSelect<GuidFilterRow>()
            .Select([row => row.Id])
            .JoinSubquery<UserRoleRow, UserRoleRow>(
                JoinType.Left,
                subquery => subquery.Select([row => row.UserId]),
                on)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"row_id\" FROM \"guid_rows\" AS \"t0\" LEFT JOIN (SELECT \"user_id\" FROM \"user_roles\") AS \"t1\" ON \"t0\".\"row_id\" = \"t1\".\"user_id\"");
    }

    /// <summary>Checks GUID correlations execute with either operand order and nullable keys.</summary>
    /// <param name="reversed">Whether the inner property appears first.</param>
    /// <param name="nullable">Whether to correlate the nullable outer key.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task GuidColumnsSupportExistsCorrelation(bool reversed, bool nullable)
    {
        Expression<Func<GuidFilterRow, UserRoleRow, bool>> on = nullable
            ? reversed ? (row, inner) => inner.UserId == row.ParentId : (row, inner) => row.ParentId == inner.UserId
            : reversed ? (row, inner) => inner.UserId == row.Id : (row, inner) => row.Id == inner.UserId;
        var query = Queries.CreateSelect<GuidFilterRow>()
            .Select([row => row.Id])
            .WhereExists<UserRoleRow>(subquery => { }, on)
            .Build();
        var column = nullable ? "parent_id" : "row_id";
        await Assert.That(query.Sql).IsEqualTo(
            $"SELECT \"t0\".\"row_id\" FROM \"guid_rows\" AS \"t0\" WHERE EXISTS (SELECT 1 FROM \"user_roles\" AS \"t0e0\" WHERE \"t0\".\"{column}\" = \"t0e0\".\"user_id\")");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE guid_rows (row_id TEXT, parent_id TEXT);
            CREATE TABLE user_roles (user_id TEXT, role_name TEXT);
            INSERT INTO guid_rows VALUES
                ('11111111-1111-1111-1111-111111111111', '11111111-1111-1111-1111-111111111111'),
                ('22222222-2222-2222-2222-222222222222', '22222222-2222-2222-2222-222222222222'),
                ('33333333-3333-3333-3333-333333333333', NULL);
            INSERT INTO user_roles VALUES ('11111111-1111-1111-1111-111111111111', 'ADMIN');
            """;
        await command.ExecuteNonQueryAsync();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(await reader.ReadAsync()).IsTrue();
        await Assert.That(reader.GetGuid(0)).IsEqualTo(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        await Assert.That(await reader.ReadAsync()).IsFalse();
    }

    /// <summary>Checks composite correlations retain every key and isolate OR filters.</summary>
    /// <param name="operation">The correlated subquery operation.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("SelectSubquery")]
    [Arguments("WhereSubquery")]
    [Arguments("WhereInSubquery")]
    [Arguments("WhereExists")]
    [Arguments("WhereNotExists")]
    public async Task CompositeCorrelationsExecute(string operation)
    {
        Expression<Func<UserRow, DepartmentRow, bool>> on = (user, department) =>
            (user.Id == department.CompanyId && department.Id == user.DepartmentId)
            && user.Name == department.Name;
        Action<ISelectQueryBuilder<DepartmentRow>> configure = departments => departments
            .Where(department => department.Name, WhereOperator.Equal, "Ada")
            .OrWhere(department => department.Name, WhereOperator.Equal, "Other");
        var builder = Queries.CreateSelect<UserRow>()
            .FromSubquery<UserRow>(users => users.Select(user => user.Id, user => user.DepartmentId, user => user.Name))
            .Select([user => user.Id]);
        switch (operation)
        {
            case "SelectSubquery":
                builder.SelectSubquery<DepartmentRow>(
                    departments =>
                    {
                        departments.Select(AggregateFunction.Count);
                        configure(departments);
                    },
                    "Matches",
                    on);
                break;
            case "WhereSubquery":
                builder.WhereSubquery<DepartmentRow>(
                    user => user.DepartmentId,
                    WhereOperator.Equal,
                    departments =>
                    {
                        departments.Select([department => department.Id]);
                        configure(departments);
                    },
                    on);
                break;
            case "WhereInSubquery":
                builder.WhereInSubquery<DepartmentRow>(
                    user => user.DepartmentId,
                    departments =>
                    {
                        departments.Select([department => department.Id]);
                        configure(departments);
                    },
                    on);
                break;
            case "WhereExists":
                builder.WhereExists(configure, on);
                break;
            case "WhereNotExists":
                builder.WhereNotExists(configure, on);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }

        var query = builder.OrderBy(user => user.Id).Build();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
            CREATE TABLE Departments (department_key INTEGER, label TEXT, CompanyId INTEGER);
            INSERT INTO Users VALUES (1,10,'Ada'),(2,10,'Ada'),(3,10,'Other'),(4,20,'Ada'),(5,20,'Other');
            INSERT INTO Departments VALUES (10,'Ada',1),(10,'Other',2),(20,'Ada',3),(20,'Other',5);
            """;
        await command.ExecuteNonQueryAsync();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(operation == "SelectSubquery"
                ? $"{reader.GetInt32(0)}:{reader.GetInt32(1)}"
                : reader.GetInt32(0).ToString());
        }

        var expected = operation switch
        {
            "SelectSubquery" => "1:1,2:0,3:0,4:0,5:1",
            "WhereNotExists" => "2,3,4",
            _ => "1,5",
        };
        await Assert.That(string.Join(",", rows)).IsEqualTo(expected);
    }

    /// <summary>Checks composite correlations reject unsupported expressions.</summary>
    /// <param name="invalidKind">The unsupported predicate shape.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task CompositeCorrelationsRejectUnsupportedPredicates(int invalidKind)
    {
        Expression<Func<UserRow, DepartmentRow, bool>> on = invalidKind switch
        {
            0 => (user, department) => user.DepartmentId == department.Id || user.Name == department.Name,
            1 => (user, department) => user.DepartmentId == department.Id && user.Name == user.Name,
            _ => (user, department) => user.DepartmentId == department.Id && user.Id > department.CompanyId,
        };
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .SelectSubquery<DepartmentRow>(departments => departments.Select(AggregateFunction.Count), "Matches", on))
            .Throws<ArgumentException>();
    }

    /// <summary>Checks correlations do not silently discard numeric casts.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CorrelationsRejectUnsupportedConversions()
    {
        Expression<Func<UserRow, DepartmentRow, bool>> converted = (row, inner) => (float)row.Id == inner.Id;
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([row => row.Id])
            .WhereExists<DepartmentRow>(subquery => { }, converted)).Throws<ArgumentException>();
    }

    /// <summary>Checks correlations do not silently discard custom equality semantics.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CorrelationsRejectCustomEqualityOperators()
    {
        Expression<Func<CustomCorrelationRow, CustomCorrelationRow, bool>> custom = (row, inner) => row.Id == inner.Id;
        await Assert.That(() => Queries.CreateSelect<CustomCorrelationRow>().Select([row => row.Id])
            .WhereExists<CustomCorrelationRow>(subquery => { }, custom)).Throws<ArgumentException>();
    }

    /// <summary>Checks nullable GUID filters preserve SQL null semantics.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NullableGuidColumnsSupportNullFilters()
    {
        var query = Queries.CreateSelect<GuidFilterRow>()
            .Select([row => row.Id])
            .Where(row => row.ParentId, WhereOperator.Equal, null)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"row_id\" FROM \"guid_rows\" WHERE \"parent_id\" IS NULL");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
    }

    /// <summary>Executes the GUID-based role lookup through the pipeline with cached parameter changes.</summary>
    /// <param name="postgres">Whether to render PostgreSQL rather than SQLite SQL.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuidRoleLookupExecutesThroughPipeline(bool postgres)
    {
        var pipeline = new SqlQueryPipeline(postgres ? new PostgreSqlDialect() : new SqliteDialect());
        var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE user_roles (user_id TEXT, role_name TEXT);
            INSERT INTO user_roles VALUES ('11111111-1111-1111-1111-111111111111', 'ADMIN');
            """;
        await command.ExecuteNonQueryAsync();
        foreach (var (userId, roleName, expected) in new[]
        {
            (id, "ADMIN", true),
            (id, "USER", false),
            (Guid.Empty, "ADMIN", false),
        })
        {
            var query = pipeline.Build(builder => builder.CreateSelect<UserRoleRow>()
                .Select([row => row.UserId])
                .Where(row => row.UserId, WhereOperator.Equal, userId)
                .AndWhere(row => row.RoleName, WhereOperator.Equal, roleName)
                .Limit(1));
            await Assert.That(query.Sql).Contains("\"user_id\" = @p0 AND \"role_name\" = @p1");
            await Assert.That(query.Parameters[0].Value).IsEqualTo(userId);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(roleName);
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(await reader.ReadAsync()).IsEqualTo(expected);
            if (expected)
            {
                await Assert.That(reader.GetGuid(0)).IsEqualTo(id);
            }

            await Assert.That(await reader.ReadAsync()).IsFalse();
        }
    }

    /// <summary>Checks pipeline column selectors do not depend on the arithmetic scalar whitelist.</summary>
    /// <param name="postgres">Whether to render PostgreSQL rather than SQLite SQL.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MappedScalarColumnsSupportPipelineFiltersAndOrdering(bool postgres)
    {
        var pipeline = new SqlQueryPipeline(postgres ? new PostgreSqlDialect() : new SqliteDialect());
        var duration = TimeSpan.FromMinutes(5);
        var payload = new byte[] { 1, 2, 3 };
        var query = pipeline.Build(builder => builder.CreateSelect<ScalarFilterRow>()
            .Select([row => row.Day])
            .Where(row => row.Day, WhereOperator.Equal, DayOfWeek.Monday)
            .AndWhere(row => row.Duration, WhereOperator.Equal, duration)
            .AndWhere(row => row.Payload, WhereOperator.Equal, payload)
            .OrWhere(row => row.OptionalDay, WhereOperator.Equal, null)
            .OrderBy(row => (object)row.Duration)
            .OrderByDescending(row => row.Day));

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"day_value\" FROM \"scalar_rows\" WHERE \"day_value\" = @p0 AND \"duration_value\" = @p1 AND \"payload_value\" = @p2 OR \"optional_day\" IS NULL ORDER BY \"duration_value\" ASC, \"day_value\" DESC");
        await Assert.That(query.Parameters.Count).IsEqualTo(3);
        await Assert.That(query.Parameters[0].Value).IsEqualTo((object)1);
        await Assert.That(query.Parameters[1].Value).IsEqualTo(duration);
        await Assert.That(query.Parameters[2].Value).IsEqualTo(payload);
    }

    /// <summary>Checks mapped column resolution still rejects ignored properties and unsupported computations.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task MappedScalarColumnsRejectInvalidSelectors()
    {
        var query = Queries.CreateSelect<ScalarFilterRow>().Select([row => row.Day]);
        await Assert.That(() => query.Where(row => row.Ignored, WhereOperator.Equal, TimeSpan.Zero))
            .Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => row.Duration.TotalSeconds, WhereOperator.Equal, 0))
            .Throws<ArgumentException>();
        await Assert.That(() => query.OrderBy(row => row.Duration.ToString()))
            .Throws<ArgumentException>();
    }

    /// <summary>Gets or sets the AttributeMappingsAndValuesExecuteCorrectly value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task AttributeMappingsAndValuesExecuteCorrectly()
    {
        var query = Queries.CreateSelect<MappedRow>()
            .Select(row => row.Id, row => row.Name)
            .Where(row => row.Name, WhereOperator.Equal, "Ada' OR 1=1 --")
            .Where(row => row.Id, WhereOperator.Equal, 7)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"row_id\", \"display\"\"name\" FROM \"mapped\"\"rows\" WHERE \"display\"\"name\" = @p0 AND \"row_id\" = @p1");
        await Assert.That(query.Parameters.Count).IsEqualTo(2);
        await Assert.That(query.Parameters[0].Value).IsEqualTo("Ada' OR 1=1 --");
        await Assert.That(query.Parameters[1].Value).IsEqualTo(7);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE "mapped""rows" (row_id INTEGER, "display""name" TEXT);
            INSERT INTO "mapped""rows" VALUES (7, 'Ada'' OR 1=1 --'), (8, 'Other');
            """;
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(7);
        await Assert.That(reader.GetString(1)).IsEqualTo("Ada' OR 1=1 --");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the NullConditionsKeepParameterNamesContiguous value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NullConditionsKeepParameterNamesContiguous()
    {
        var query = Queries.CreateSelect<PlainRow>()
            .Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, null)
            .Where(row => row.Id, WhereOperator.Equal, 1)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Name\" FROM \"PlainRow\" WHERE \"Name\" IS NULL AND \"Id\" = @p0");
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
        await Assert.That(query.Parameters[0].Name).IsEqualTo("@p0");
    }

    /// <summary>Checks database-null comparisons against real SQLite rows.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <param name="cached">Whether to reuse cached SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DatabaseNullComparisonsUseNullPredicates(bool typed, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var queries = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'NullKey')";
        command.ExecuteNonQuery();
        foreach (var (op, keyword, expected) in new[]
        {
            (WhereOperator.Equal, "IS NULL", "3"),
            (WhereOperator.NotEqual, "IS NOT NULL", "1,2"),
        })
        {
            foreach (var value in new object?[] { null, DBNull.Value })
            {
                var query = typed
                    ? queries.CreateSelect<NullableUserRow>().Select([user => user.Id])
                        .Where(user => user.DepartmentId, op, value).OrderBy(user => user.Id).Build()
                    : queries.CreateSelect().Select("Id").From("Users")
                        .Where("department_id", op, value).OrderBy("Id").Build();
                await Assert.That(query.Sql).IsEqualTo(
                    $"SELECT \"Id\" FROM \"Users\" WHERE \"department_id\" {keyword} ORDER BY \"Id\" ASC");
                await Assert.That(query.Parameters.Count).IsEqualTo(0);
                SetQuery(command, query);
                await using var reader = await command.ExecuteReaderAsync();
                var ids = new List<int>();
                while (reader.Read())
                {
                    ids.Add(reader.GetInt32(0));
                }

                await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
            }
        }
    }

    /// <summary>Checks invalid database-null filters do not modify the builder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DatabaseNullValuesAreRejectedWhereNonNullValuesAreRequired()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users");
        await Assert.That(() => builder.Where("Id", WhereOperator.In, new object[] { 1, DBNull.Value }))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.GreaterThan, DBNull.Value))
            .Throws<ArgumentNullException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.Between, 1, DBNull.Value))
            .Throws<ArgumentNullException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.Between, DBNull.Value, 2))
            .Throws<ArgumentNullException>();
        await Assert.That(builder.Where("Id", WhereOperator.Equal, 1).Build().Sql)
            .IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE \"Id\" = @p0");
    }

    /// <summary>Checks a failed nested filter callback leaves no partial predicates behind.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectedNestedNullFiltersLeaveExistingConditionsUnchanged(bool typed)
    {
        IBuiltQuery query;
        if (typed)
        {
            var builder = Queries.CreateSelect<NullableUserRow>().Select([user => user.Id])
                .Where(user => user.Id, WhereOperator.Equal, 1);
            await Assert.That(() => builder.OrWhere(group => group
                .Where(user => user.Id, WhereOperator.Equal, 2)
                .AndWhere(nested => nested.Where(user => user.Id, WhereOperator.In, new object[] { 3, DBNull.Value }))))
                .Throws<ArgumentException>();
            query = builder.AndWhere(user => user.DepartmentId, WhereOperator.IsNotNull, DBNull.Value).Build();
        }
        else
        {
            var builder = Queries.CreateSelect().Select("Id").From("Users")
                .Where("Id", WhereOperator.Equal, 1);
            await Assert.That(() => builder.OrWhere(group => group
                .Where("Id", WhereOperator.Equal, 2)
                .AndWhere(nested => nested.Where("Id", WhereOperator.In, new object[] { 3, DBNull.Value }))))
                .Throws<ArgumentException>();
            query = builder.AndWhere("department_id", WhereOperator.IsNotNull, DBNull.Value).Build();
        }

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE \"Id\" = @p0 AND \"department_id\" IS NOT NULL");
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
        await Assert.That(query.Parameters[0].Value).IsEqualTo(1);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Checks a rejected column list leaves existing selections unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidStringSelectionsDoNotModifyTheBuilder()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users");
        foreach (var invalid in new string[] { null!, string.Empty, " " })
        {
            await Assert.That(() => builder.Select("Name", invalid)).Throws<ArgumentException>();
        }

        await Assert.That(builder.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
        await Assert.That(builder.Select("Name").Build().Sql).IsEqualTo("SELECT \"Id\", \"Name\" FROM \"Users\"");
    }

    /// <summary>Gets or sets the InvalidSelectionsAreRejected value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidSelectionsAreRejected()
    {
        await Assert.That(() => Queries.CreateSelect<MappedRow>().Select([row => row.Ignored]))
            .Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateSelect<PlainRow>().Select(row => row.Name!.Length))
            .Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateSelect<PlainRow>().Select(row => row.Id + 1))
            .Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateSelect<PlainRow>().Select())
            .Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateSelect<PlainRow>().Build())
            .Throws<InvalidOperationException>();
    }

    /// <summary>Gets or sets the StringBasedSelectRemainsAvailable value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StringBasedSelectRemainsAvailable()
    {
        var query = Queries.CreateSelect()
            .Select("Id", "Name").From("Users").Where("Name", WhereOperator.Equal, "Ada").Build();

        await Assert.That(query.Sql).IsEqualTo("SELECT \"Id\", \"Name\" FROM \"Users\" WHERE \"Name\" = @p0");
        await Assert.That(query.Parameters[0].Value).IsEqualTo("Ada");
    }

    /// <summary>Checks wildcard projections execute and preserve source qualification.</summary>
    /// <param name="useAlias">Whether to use the SelectAll alias.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WildcardSelectionsExecute(bool useAlias)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Users (Id INTEGER, Name TEXT); INSERT INTO Users VALUES (1, 'Ada');";
        command.ExecuteNonQuery();

        var builder = Queries.CreateSelect();
        var all = (useAlias ? builder.SelectAll() : builder.Select("*")).From("Users", "u")
            .Where("Id", WhereOperator.Equal, 1).Build();
        await Assert.That(all.Sql).IsEqualTo("SELECT * FROM \"Users\" AS \"u\" WHERE \"u\".\"Id\" = @p0");
        SetQuery(command, all);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.FieldCount).IsEqualTo(2);
            await Assert.That(reader.GetString(1)).IsEqualTo("Ada");
        }

        var joined = Queries.CreateSelect().SelectColumn("*", "u").From("Users", "u")
            .Join(JoinType.Cross, "Users", "other").Build();
        await Assert.That(joined.Sql).IsEqualTo(
            "SELECT \"u\".* FROM \"Users\" AS \"u\" CROSS JOIN \"Users\" AS \"other\"");
        SetQuery(command, joined);
        await using var joinedReader = await command.ExecuteReaderAsync();
        await Assert.That(joinedReader.Read()).IsTrue();
        await Assert.That(joinedReader.FieldCount).IsEqualTo(2);
    }

    /// <summary>Checks typed wildcard selection with expression filters and diagnostic previews.</summary>
    /// <param name="useAlias">Whether to use the SelectAll alias.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TypedWildcardSelectionExecutes(bool useAlias)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
            INSERT INTO Users VALUES (1, 10, 'a*gmail.com'), (2, 20, 'a@gmail.com');
            """;
        command.ExecuteNonQuery();

        var builder = Queries.CreateSelect<UserRow>()
            .Where(user => user.Name.EndsWith("*gmail.com"));
        var query = (useAlias ? builder.SelectAll() : builder.Select("*")).Build();
        await Assert.That(query.Sql.StartsWith("SELECT * FROM \"Users\" WHERE ", StringComparison.Ordinal)).IsTrue();
        var preview = query.ToString(formatted: true, inlineParameters: true);
        await Assert.That(preview.Contains("'*gmail.com'", StringComparison.Ordinal)).IsTrue();
        await Assert.That(preview.Contains("@p", StringComparison.Ordinal)).IsFalse();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.FieldCount).IsEqualTo(3);
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Checks typed wildcard validation and joined query semantics.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedWildcardSelectionValidatesAndIncludesJoinedSources()
    {
        var builder = Queries.CreateSelect<UserRow>().Select([row => row.Id]);
        foreach (var invalid in new string[] { null!, string.Empty, "Name", " * " })
        {
            await Assert.That(() => builder.Select(invalid)).Throws<ArgumentException>();
        }

        await Assert.That(builder.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
        var joined = Queries.CreateSelect<UserRow>().Join<DepartmentRow>(JoinType.Cross).Select("*").Build();
        await Assert.That(joined.Sql).IsEqualTo(
            "SELECT * FROM \"Users\" AS \"t0\" CROSS JOIN \"Departments\" AS \"t1\"");
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select("*").GroupBy(row => row.Id).Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([row => row.Id])
            .WhereInSubquery<UserRow>(row => row.Id, sub => sub.Select("*"))).Throws<InvalidOperationException>();
    }

    /// <summary>Checks wildcard validation and unknown UNION output sizes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WildcardSelectionsRespectQueryShapes()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users");
        await Assert.That(() => builder.SelectSubquery(sub => sub.Select("*").From("Users"), "Value"))
            .Throws<InvalidOperationException>();
        await Assert.That(() => builder.WhereInSubquery("Id", sub => sub.Select("*").From("Users")))
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect().Select("Id")
            .FromSubquery(sub => sub.Select("*").From("Users"), "u")).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect().Select("*").From("Users").GroupBy("Id").Build())
            .Throws<InvalidOperationException>();

        var union = Queries.CreateSelect().Select("*").From("Users")
            .UnionAll(sub => sub.Select("Id", "Name").From("Users")).OrderBy("Id").Build();
        await Assert.That(union.Sql).IsEqualTo(
            "SELECT * FROM \"Users\" UNION ALL SELECT \"Id\", \"Name\" FROM \"Users\" ORDER BY \"Id\" ASC");
    }

    /// <summary>Gets or sets the ComparisonOperatorsProduceCorrectSqlAndRows value.</summary>
    /// <param name="operator">The SQL comparison operator.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(WhereOperator.Equal, "=", "1")]
    [Arguments(WhereOperator.NotEqual, "<>", "2")]
    [Arguments(WhereOperator.GreaterThan, ">", "2")]
    [Arguments(WhereOperator.GreaterThanOrEqual, ">=", "1,2")]
    [Arguments(WhereOperator.LessThan, "<", "")]
    [Arguments(WhereOperator.LessThanOrEqual, "<=", "1")]
    public async Task ComparisonOperatorsProduceCorrectSqlAndRows(WhereOperator @operator, string keyword, string expectedRows)
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Where(user => user.Id, @operator, 1)
            .Build();
        var stringQuery = Queries.CreateSelect()
            .Select("Id").From("Users").Where("Id", @operator, 1).Build();

        await Assert.That(query.Sql).IsEqualTo($"SELECT \"Id\" FROM \"Users\" WHERE \"Id\" {keyword} @p0");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
        await Assert.That(query.Parameters[0].Value).IsEqualTo(1);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<int>();
        while (reader.Read())
        {
            rows.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", rows.Order())).IsEqualTo(expectedRows);
    }

    /// <summary>Gets or sets the InAndBetweenSnapshotValuesAndKeepParametersContiguous value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InAndBetweenSnapshotValuesAndKeepParametersContiguous()
    {
        var ids = new List<int> { 1, 2, 3 };
        var builder = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Where(user => user.Name, WhereOperator.IsNotNull)
            .Where(user => user.Id, WhereOperator.In, ids)
            .Where(user => user.Id, WhereOperator.Between, 1, 2);
        ids.Clear();
        var query = builder.Build();
        var stringQuery = Queries.CreateSelect()
            .Select("Id").From("Users")
            .Where("Name", WhereOperator.IsNotNull)
            .Where("Id", WhereOperator.In, new[] { 1, 2, 3 })
            .Where("Id", WhereOperator.Between, 1, 2)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE \"Name\" IS NOT NULL AND \"Id\" IN (@p0, @p1, @p2) AND \"Id\" BETWEEN @p3 AND @p4");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await Assert.That(query.Parameters.Count).IsEqualTo(5);
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("1,2,3,1,2");
        await Assert.That(query.Parameters[4].Name).IsEqualTo("@p4");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, 10, 'Other')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<int>();
        while (reader.Read())
        {
            rows.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", rows.Order())).IsEqualTo("1,2");
    }

    /// <summary>Gets or sets the NullOperatorsExecuteWithoutParameters value.</summary>
    /// <param name="operator">The SQL comparison operator.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(WhereOperator.Equal, "IS NULL", "3")]
    [Arguments(WhereOperator.NotEqual, "IS NOT NULL", "1,2")]
    [Arguments(WhereOperator.IsNull, "IS NULL", "3")]
    [Arguments(WhereOperator.IsNotNull, "IS NOT NULL", "1,2")]
    public async Task NullOperatorsExecuteWithoutParameters(WhereOperator @operator, string keyword, string expectedRows)
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Where(user => user.Name, @operator)
            .Build();

        await Assert.That(query.Sql).IsEqualTo($"SELECT \"Id\" FROM \"Users\" WHERE \"Name\" {keyword}");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, 10, NULL)";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<int>();
        while (reader.Read())
        {
            rows.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", rows.Order())).IsEqualTo(expectedRows);
    }

    /// <summary>Gets or sets the InvalidWhereArgumentsDoNotMutateTheBuilder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidWhereArgumentsDoNotMutateTheBuilder()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users");
        await Assert.That(() => builder.Where("Id", (WhereOperator)999, 1))
            .Throws<ArgumentOutOfRangeException>();
        foreach (var @operator in new[]
                 {
                     WhereOperator.GreaterThan, WhereOperator.GreaterThanOrEqual,
                     WhereOperator.LessThan, WhereOperator.LessThanOrEqual, WhereOperator.Like,
                 })
        {
            await Assert.That(() => builder.Where("Id", @operator))
                .Throws<ArgumentNullException>();
        }

        await Assert.That(() => builder.Where("Id", WhereOperator.In))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.In, "1,2"))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.In, Array.Empty<int>()))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.In, new object?[] { 1, null }))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.Between, null, 2))
            .Throws<ArgumentNullException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.Between, 1))
            .Throws<ArgumentNullException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.IsNull, 1))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.IsNotNull, 1))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Id", WhereOperator.Equal, 1, 2))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where("Name", WhereOperator.Like, 1))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Where(string.Empty, WhereOperator.Equal, 1))
            .Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateSelect<MappedRow>().Where(row => row.Ignored, WhereOperator.Equal, "value"))
            .Throws<ArgumentException>();

        var query = builder.Where("Id", WhereOperator.Equal, 1).Build();
        await Assert.That(query.Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE \"Id\" = @p0");
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
    }

    /// <summary>Gets or sets the GroupsControlAndOrPrecedence value.</summary>
    /// <param name="grouped">The grouped value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false, "0,2")]
    [Arguments(true, "2")]
    public async Task GroupsControlAndOrPrecedence(bool grouped, string expectedRows)
    {
        var builder = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .AndWhere(user => user.Id, WhereOperator.GreaterThan, 1);
        var stringBuilder = Queries.CreateSelect()
            .Select("Id").From("Users")
            .AndWhere("Id", WhereOperator.GreaterThan, 1);
        if (grouped)
        {
            builder.AndWhere(group => group
                .Where(user => user.Name, WhereOperator.Equal, "Ada")
                .OrWhere(user => user.Name, WhereOperator.Equal, "Grace"));
            stringBuilder.AndWhere(group => group
                .Where("Name", WhereOperator.Equal, "Ada")
                .OrWhere("Name", WhereOperator.Equal, "Grace"));
        }
        else
        {
            builder.Where(user => user.Name, WhereOperator.Equal, "Ada")
                .OrWhere(user => user.Name, WhereOperator.Equal, "Grace");
            stringBuilder.Where("Name", WhereOperator.Equal, "Ada")
                .OrWhere("Name", WhereOperator.Equal, "Grace");
        }

        var query = builder.Build();
        var names = "\"Name\" = @p1 OR \"Name\" = @p2";
        await Assert.That(query.Sql).IsEqualTo(
            $"SELECT \"Id\" FROM \"Users\" WHERE \"Id\" > @p0 AND {(grouped ? $"({names})" : names)}");
        await Assert.That(stringBuilder.Build().Sql).IsEqualTo(query.Sql);
        await Assert.That(query.Parameters.Count).IsEqualTo(3);
        await Assert.That(query.Parameters[1].Value).IsEqualTo("Ada");
        await Assert.That(query.Parameters[2].Value).IsEqualTo("Grace");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (0, 99, 'Grace'), (3, 99, 'Other')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<int>();
        while (reader.Read())
        {
            rows.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", rows.Order())).IsEqualTo(expectedRows);
    }

    /// <summary>Gets or sets the NestedGroupsSupportJoinedColumnsBetweenInAndNullChecks value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NestedGroupsSupportJoinedColumnsBetweenInAndNullChecks()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(user => user.Id, WhereOperator.Between, 1, 2)
            .AndWhere(group => group
                .Where((DepartmentRow department) => department.Name, WhereOperator.Like, "Eng%")
                .OrWhere(nested => nested
                    .OrWhere((DepartmentRow department) => department.Name, WhereOperator.IsNull)
                    .AndWhere(user => user.Id, WhereOperator.In, new[] { 2, 3 })))
            .OrWhere(group => group
                .Where(user => user.Name, WhereOperator.Equal, "Nobody' OR 1=1 --")
                .AndWhere(user => user.Id, WhereOperator.Equal, 4))
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE \"t0\".\"Id\" BETWEEN @p0 AND @p1 AND (\"t1\".\"label\" LIKE @p2 OR (\"t1\".\"label\" IS NULL AND \"t0\".\"Id\" IN (@p3, @p4))) OR (\"t0\".\"Name\" = @p5 AND \"t0\".\"Id\" = @p6)");
        await Assert.That(query.Parameters.Count).IsEqualTo(7);
        await Assert.That(query.Parameters[5].Value).IsEqualTo("Nobody' OR 1=1 --");
        await Assert.That(query.Parameters[6].Name).IsEqualTo("@p6");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, 99, 'Other'), (4, 99, 'Nobody')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<int>();
        while (reader.Read())
        {
            rows.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", rows.Order())).IsEqualTo("1,2");
    }

    /// <summary>Gets or sets the FirstOrWhereAndNestedStringGroupsAreSnapshotted value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task FirstOrWhereAndNestedStringGroupsAreSnapshotted()
    {
        IWhereGroup? captured = null;
        var builder = Queries.CreateSelect().Select("Id").From("Users")
            .OrWhere(group =>
            {
                captured = group;
                group.OrWhere("Id", WhereOperator.Equal, 1)
                    .Where(nested => nested
                        .Where("Name", WhereOperator.IsNotNull)
                        .OrWhere("Id", WhereOperator.Equal, 2));
            })
            .Where("Id", WhereOperator.LessThan, 3);
        captured!.OrWhere("Id", WhereOperator.Equal, 99);
        var query = builder.Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE (\"Id\" = @p0 AND (\"Name\" IS NOT NULL OR \"Id\" = @p1)) AND \"Id\" < @p2");
        await Assert.That(query.Parameters.Count).IsEqualTo(3);
        await Assert.That(builder.Build().Sql).IsEqualTo(query.Sql);
        var typed = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .OrWhere(user => user.Id, WhereOperator.Equal, 1).Build();
        await Assert.That(typed.Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE \"Id\" = @p0");
    }

    /// <summary>Gets or sets the InvalidGroupsDoNotMutateTheBuilder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidGroupsDoNotMutateTheBuilder()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users")
            .Where("Id", WhereOperator.Equal, 1);
        await Assert.That(() => builder.AndWhere(group => { })).Throws<ArgumentException>();
        await Assert.That(() => builder.OrWhere(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => builder.Where(group => group
            .Where("Id", WhereOperator.Equal, 2)
            .AndWhere(nested => { }))).Throws<ArgumentException>();
        await Assert.That(() => builder.OrWhere(group =>
        {
            group.Where("Id", WhereOperator.Equal, 2);
            throw new InvalidOperationException("Callback failed.");
        })).Throws<InvalidOperationException>();
        await Assert.That(builder.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE \"Id\" = @p0");

        var typed = Queries.CreateSelect<MappedRow>().Select([row => row.Id]);
        await Assert.That(() => typed.Where(group => { })).Throws<ArgumentException>();
        await Assert.That(() => typed.AndWhere(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => typed.OrWhere(group => group
            .Where(row => row.Id, WhereOperator.Equal, 1)
            .OrWhere(row => row.Ignored, WhereOperator.Equal, "ignored"))).Throws<ArgumentException>();
        await Assert.That(() => typed.Where(group => group
            .Where((DepartmentRow department) => department.Name, WhereOperator.IsNull))).Throws<InvalidOperationException>();
        await Assert.That(typed.Build().Sql).IsEqualTo("SELECT \"row_id\" FROM \"mapped\"\"rows\"");
    }

    /// <summary>Gets or sets the JoinTypesProduceCorrectSqlAndRows value.</summary>
    /// <param name="joinType">The join type value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(JoinType.Inner, "INNER", "1:Engineering")]
    [Arguments(JoinType.Left, "LEFT", "1:Engineering,2:null")]
    [Arguments(JoinType.Right, "RIGHT", "1:Engineering,null:Sales")]
    [Arguments(JoinType.Full, "FULL", "1:Engineering,2:null,null:Sales")]
    [Arguments(JoinType.Cross, "CROSS", "1:Engineering,1:Sales,2:Engineering,2:Sales")]
    public async Task JoinTypesProduceCorrectSqlAndRows(JoinType joinType, string keyword, string expectedRows)
    {
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Select<DepartmentRow>(department => department.Name);
        await Assert.That(() => builder.Build()).Throws<InvalidOperationException>();
        if (joinType == JoinType.Cross)
        {
            builder.Join<DepartmentRow>(joinType);
        }
        else
        {
            builder.Join<DepartmentRow>(joinType, (user, department) => user.DepartmentId == department.Id);
        }

        var query = builder.Build();
        var expectedSql = $"SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" {keyword} JOIN \"Departments\" AS \"t1\"";
        if (joinType != JoinType.Cross)
        {
            expectedSql += " ON \"t0\".\"department_id\" = \"t1\".\"department_key\"";
        }

        await Assert.That(query.Sql).IsEqualTo(expectedSql);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (reader.Read())
        {
            var id = reader.IsDBNull(0) ? "null" : reader.GetInt32(0).ToString();
            var name = reader.IsDBNull(1) ? "null" : reader.GetString(1);
            rows.Add($"{id}:{name}");
        }

        await Assert.That(string.Join(",", rows.Order(StringComparer.Ordinal))).IsEqualTo(expectedRows);
    }

    /// <summary>Gets or sets the NullableForeignKeysCanJoinNonNullableKeys value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NullableForeignKeysCanJoinNonNullableKeys()
    {
        var query = Queries.CreateSelect<NullableUserRow>()
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Select([user => user.Id])
            .Select<DepartmentRow>(department => department.Name)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\"");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'Linus')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (reader.Read())
        {
            var name = reader.IsDBNull(1) ? "null" : reader.GetString(1);
            rows.Add($"{reader.GetInt32(0)}:{name}");
        }

        await Assert.That(string.Join(",", rows.Order(StringComparer.Ordinal)))
            .IsEqualTo("1:Engineering,2:null,3:null");
    }

    /// <summary>Gets or sets the ChainedJoinsCanSelectAndFilterJoinedModels value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ChainedJoinsCanSelectAndFilterJoinedModels()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select([user => user.Name])
            .Where(user => user.Id, WhereOperator.Equal, 1)
            .Join<DepartmentRow>(JoinType.Inner, (user, department) => department.Id == user.DepartmentId)
            .Join<DepartmentRow, CompanyRow>(JoinType.Left, (department, company) => department.CompanyId == company.Id)
            .Select<DepartmentRow>(department => department.Name)
            .Select<CompanyRow>(company => company.Name)
            .Where((DepartmentRow department) => department.Name, WhereOperator.Like, "Eng%")
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Name\", \"t1\".\"label\", \"t2\".\"Name\" FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" LEFT JOIN \"Companies\" AS \"t2\" ON \"t1\".\"CompanyId\" = \"t2\".\"Id\" WHERE \"t0\".\"Id\" = @p0 AND \"t1\".\"label\" LIKE @p1");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(reader.GetString(1)).IsEqualTo("Engineering");
        await Assert.That(reader.GetString(2)).IsEqualTo("Example");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the InvalidJoinsDoNotMutateTheBuilder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidJoinsDoNotMutateTheBuilder()
    {
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id]);
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Id])
                .Select<DepartmentRow>(department => department.Name).Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => builder.Join<DepartmentRow>((JoinType)999))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Inner))
            .Throws<ArgumentNullException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Cross, (user, department) => user.DepartmentId == department.Id))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId > department.Id))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == user.Id))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == 10))
            .Throws<ArgumentException>();

        var query = builder.Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == department.Id)
            .Select<DepartmentRow>(department => department.Name).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\"");
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Cross))
            .Throws<NotSupportedException>();
        await Assert.That(() => builder.Join<UserRow>(JoinType.Cross))
            .Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the FactoryCreatesIndependentBuilderState value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task FactoryCreatesIndependentBuilderState()
    {
        var first = Queries.CreateSelect<UserRow>();
        var second = Queries.CreateSelect<UserRow>();
        first.Select([user => user.Id])
            .Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == department.Id)
            .Where(user => user.Id, WhereOperator.Equal, 1);
        second.Select([user => user.Name])
            .Where(user => user.Id, WhereOperator.Equal, 2);

        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Name])
                .Select<DepartmentRow>(department => department.Name).Build())
            .Throws<InvalidOperationException>();
        var firstQuery = first.Build();
        var secondQuery = second.Build();
        await Assert.That(firstQuery.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE \"t0\".\"Id\" = @p0");
        await Assert.That(secondQuery.Sql).IsEqualTo(
            "SELECT \"Name\" FROM \"Users\" WHERE \"Id\" = @p0");
        await Assert.That(firstQuery.Parameters[0].Value).IsEqualTo(1);
        await Assert.That(secondQuery.Parameters[0].Value).IsEqualTo(2);
    }

    /// <summary>Gets or sets the OrderingRespectsMappingsDirectionsAndTieBreakers value.</summary>
    /// <param name="descending">The descending value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false, "ASC", "7,3,2")]
    [Arguments(true, "DESC", "2,7,3")]
    public async Task OrderingRespectsMappingsDirectionsAndTieBreakers(bool descending, string keyword, string expectedRows)
    {
        var builder = Queries.CreateSelect<MappedRow>().Select([row => row.Id]);
        var stringBuilder = Queries.CreateSelect().Select("row_id").From("mapped\"rows");
        if (descending)
        {
            builder.OrderByDescending(row => row.Name);
            stringBuilder.OrderByDescending("display\"name");
        }
        else
        {
            builder.OrderBy(row => row.Name);
            stringBuilder.OrderBy("display\"name");
        }

        var query = builder.OrderByDescending(row => row.Id)
            .Where(row => row.Id, WhereOperator.GreaterThan, 0).Build();
        var stringQuery = stringBuilder.OrderByDescending("row_id")
            .Where("row_id", WhereOperator.GreaterThan, 0).Build();
        await Assert.That(query.Sql).IsEqualTo(
            $"SELECT \"row_id\" FROM \"mapped\"\"rows\" WHERE \"row_id\" > @p0 ORDER BY \"display\"\"name\" {keyword}, \"row_id\" DESC");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
        await Assert.That(query.Parameters[0].Value).IsEqualTo(0);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE "mapped""rows" (row_id INTEGER, "display""name" TEXT);
            INSERT INTO "mapped""rows" VALUES (3, 'Same'), (2, 'Zed'), (7, 'Same'), (-1, 'Other');
            """;
        command.ExecuteNonQuery();
        foreach (var builtQuery in new[] { query, stringQuery })
        {
            SetQuery(command, builtQuery);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<int>();
            while (reader.Read())
            {
                rows.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", rows)).IsEqualTo(expectedRows);
        }
    }

    /// <summary>Gets or sets the JoinedOrderingQualifiesAllSortKeys value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task JoinedOrderingQualifiesAllSortKeys()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Select([user => user.Name])
            .OrderBy(user => user.Id)
            .Join<DepartmentRow>(JoinType.Cross)
            .Select<DepartmentRow>(department => department.Name)
            .OrderByDescending((DepartmentRow department) => department.Name)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\", \"t0\".\"Name\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" CROSS JOIN \"Departments\" AS \"t1\" ORDER BY \"t0\".\"Id\" ASC, \"t1\".\"label\" DESC");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add($"{reader.GetInt32(0)}:{reader.GetString(2)}");
        }

        await Assert.That(string.Join(",", rows)).IsEqualTo("1:Sales,1:Engineering,2:Sales,2:Engineering");
    }

    /// <summary>Gets or sets the InvalidOrderingDoesNotMutateTheBuilder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidOrderingDoesNotMutateTheBuilder()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users");
        await Assert.That(() => builder.OrderBy(" "))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.OrderByDescending(" "))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.OrderBy(null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => builder.OrderByDescending(null!))
            .Throws<ArgumentNullException>();
        await Assert.That(builder.OrderBy("Id").Build().Sql)
            .IsEqualTo("SELECT \"Id\" FROM \"Users\" ORDER BY \"Id\" ASC");

        var typed = Queries.CreateSelect<MappedRow>().Select([row => row.Id]);
        await Assert.That(() => typed.OrderBy(row => row.Ignored))
            .Throws<ArgumentException>();
        await Assert.That(() => typed.OrderByDescending(row => row.Ignored))
            .Throws<ArgumentException>();
        await Assert.That(Queries.CreateSelect<MappedRow>().Select([row => row.Id])
            .OrderBy(row => row.Name.Length).Build().Sql)
            .Contains("unicode(substr(source, position, 1))");
        await Assert.That(Queries.CreateSelect<MappedRow>().Select([row => row.Id])
            .OrderBy(row => row.Id + 1).Build().Sql)
            .IsEqualTo("SELECT \"row_id\" FROM \"mapped\"\"rows\" ORDER BY (\"row_id\" + @p0) ASC");
        await Assert.That(() => typed.OrderBy<int>(null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => typed.OrderBy((DepartmentRow department) => department.Name))
            .Throws<InvalidOperationException>();
        await Assert.That(() => typed.OrderByDescending((DepartmentRow department) => department.Name))
            .Throws<InvalidOperationException>();
        await Assert.That(typed.OrderBy(row => row.Id).Build().Sql)
            .IsEqualTo("SELECT \"row_id\" FROM \"mapped\"\"rows\" ORDER BY \"row_id\" ASC");
    }

    /// <summary>Gets or sets the SetQuery value.</summary>
    /// <param name="command">The command value.</param>
    /// <param name="query">The query value.</param>
    private static void SetQuery(SqliteCommand command, IBuiltQuery query)
    {
        command.CommandText = query.Sql;
        command.Parameters.Clear();
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }
    }

    /// <summary>Gets or sets the CreateJoinDatabase value.</summary>
    /// <returns>The operation result.</returns>
    private static SqliteConnection CreateJoinDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
                CREATE TABLE Departments (department_key INTEGER, label TEXT, CompanyId INTEGER);
                CREATE TABLE Companies (Id INTEGER, Name TEXT);
                INSERT INTO Users VALUES (1, 10, 'Ada'), (2, 99, 'Grace');
                INSERT INTO Departments VALUES (10, 'Engineering', 100), (20, 'Sales', 100);
                INSERT INTO Companies VALUES (100, 'Example');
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

    private readonly struct CustomCorrelationKey
    {
        public int Value { get; init; }

        public static bool operator ==(CustomCorrelationKey left, CustomCorrelationKey right) =>
            throw new InvalidOperationException("Custom equality must not be evaluated.");

        public static bool operator !=(CustomCorrelationKey left, CustomCorrelationKey right) =>
            throw new InvalidOperationException("Custom equality must not be evaluated.");

        public override bool Equals(object? obj) => obj is CustomCorrelationKey other && this.Value == other.Value;

        public override int GetHashCode() => this.Value.GetHashCode();
    }

    [Table("guid_rows")]
    private sealed class GuidFilterRow
    {
        [Column("row_id")]
        public Guid Id { get; set; }

        [Column("parent_id")]
        public Guid? ParentId { get; set; }
    }

    private sealed class CustomCorrelationRow
    {
        public CustomCorrelationKey Id { get; set; }
    }

    [Table("user_roles")]
    private sealed class UserRoleRow
    {
        [Column("user_id")]
        public Guid UserId { get; set; }

        [Column("role_name")]
        public string RoleName { get; set; } = string.Empty;
    }

    [Table("scalar_rows")]
    private sealed class ScalarFilterRow
    {
        [Column("day_value")]
        public DayOfWeek Day { get; set; }

        [Column("optional_day")]
        public DayOfWeek? OptionalDay { get; set; }

        [Column("duration_value")]
        public TimeSpan Duration { get; set; }

        [Column("payload_value")]
        public byte[] Payload { get; set; } = [];

        [NotMapped]
        public TimeSpan Ignored { get; set; }
    }
}
