using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

namespace Core.Tests;

public sealed partial class SelectQueryBuilderTests
{
    [Test]
    public async Task DistinctAppliesToTheEntireProjection()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select(user => user.Name, user => user.DepartmentId)
            .Where(user => user.Name, WhereOperator.Equal, "Grace")
            .Distinct().Distinct()
            .OrderBy(user => user.DepartmentId)
            .Build();
        var stringQuery = Queries.CreateSelect().From("Users")
            .Select("Name", "department_id").Distinct()
            .Where("Name", WhereOperator.Equal, "Grace").OrderBy("department_id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT DISTINCT \"Name\", \"department_id\" FROM \"Users\" WHERE \"Name\" = @p0 ORDER BY \"department_id\" ASC");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (7, 10, 'Grace')";
        command.ExecuteNonQuery();
        foreach (var builtQuery in new[] { query, stringQuery })
        {
            SetQuery(command, builtQuery);
            await using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add($"{reader.GetString(0)}:{reader.GetInt32(1)}");
            }

            await Assert.That(string.Join(",", rows)).IsEqualTo("Grace:10,Grace:99");
        }
    }

    [Test]
    public async Task GroupedAggregatesAndHavingExecuteInClauseOrder()
    {
        var query = Queries.CreateSelect<UserRow>()
            .HavingCount(WhereOperator.GreaterThan, 2)
            .Having(AggregateFunction.Sum, user => user.Id, WhereOperator.Between, 10, 20)
            .OrderBy(user => user.DepartmentId)
            .Select(user => user.DepartmentId)
            .SelectCount("total\"rows")
            .SelectAggregate(AggregateFunction.Count, user => user.Name)
            .SelectAggregate(AggregateFunction.Sum, user => user.Id)
            .SelectAggregate(AggregateFunction.Average, user => user.Id)
            .SelectAggregate(AggregateFunction.Min, user => user.Id)
            .SelectAggregate(AggregateFunction.Max, user => user.Id)
            .GroupBy(user => user.DepartmentId)
            .Where(user => user.Id, WhereOperator.GreaterThanOrEqual, 1)
            .Build();
        var stringQuery = Queries.CreateSelect().From("Users").Select("department_id")
            .SelectCount("total\"rows")
            .SelectAggregate(AggregateFunction.Count, "Name")
            .SelectAggregate(AggregateFunction.Sum, "Id")
            .SelectAggregate(AggregateFunction.Average, "Id")
            .SelectAggregate(AggregateFunction.Min, "Id")
            .SelectAggregate(AggregateFunction.Max, "Id")
            .Where("Id", WhereOperator.GreaterThanOrEqual, 1).GroupBy("department_id")
            .HavingCount(WhereOperator.GreaterThan, 2)
            .Having(AggregateFunction.Sum, WhereOperator.Between, 10, "Id", 20)
            .OrderBy("department_id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"department_id\", COUNT(*) AS \"total\"\"rows\", COUNT(\"Name\"), SUM(\"Id\"), AVG(\"Id\"), MIN(\"Id\"), MAX(\"Id\") FROM \"Users\" WHERE \"Id\" >= @p0 GROUP BY \"department_id\" HAVING COUNT(*) > @p1 AND SUM(\"Id\") BETWEEN @p2 AND @p3 ORDER BY \"department_id\" ASC");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("1,2,10,20");
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        foreach (var builtQuery in new[] { query, stringQuery })
        {
            SetQuery(command, builtQuery);
            await using var reader = command.ExecuteReader();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(10);
            await Assert.That(reader.GetInt32(1)).IsEqualTo(4);
            await Assert.That(reader.GetInt32(2)).IsEqualTo(3);
            await Assert.That(reader.GetInt32(3)).IsEqualTo(14);
            await Assert.That(reader.GetDouble(4)).IsEqualTo(3.5);
            await Assert.That(reader.GetInt32(5)).IsEqualTo(1);
            await Assert.That(reader.GetInt32(6)).IsEqualTo(6);
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    [Test]
    public async Task GroupByCallsAppendKeysAndSupportJoinedModels()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == department.Id)
            .Select<DepartmentRow>(department => department.Name)
            .Select(user => user.Name)
            .SelectCount()
            .SelectAggregate(AggregateFunction.Sum, (DepartmentRow department) => department.Id)
            .GroupBy<DepartmentRow>(department => department.Name)
            .GroupBy(user => user.Name)
            .Having(AggregateFunction.Count, (DepartmentRow department) => department.Name, WhereOperator.GreaterThan, 0)
            .OrderBy(user => user.Name)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t1\".\"label\", \"t0\".\"Name\", COUNT(*), SUM(\"t1\".\"department_key\") FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" GROUP BY \"t1\".\"label\", \"t0\".\"Name\" HAVING COUNT(\"t1\".\"label\") > @p0 ORDER BY \"t0\".\"Name\" ASC");
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add($"{reader.GetString(0)}:{(reader.IsDBNull(1) ? "null" : reader.GetString(1))}:{reader.GetInt32(2)}:{reader.GetInt32(3)}");
        }

        await Assert.That(string.Join(",", rows))
            .IsEqualTo("Engineering:null:1:10,Engineering:Ada:1:10,Engineering:Linus:1:10,Engineering:Other:1:10");
    }

    [Test]
    public async Task GlobalAggregateHavingCanFilterTheSingleAggregateRow()
    {
        var builder = Queries.CreateSelect<UserRow>().SelectCount("count")
            .HavingCount(WhereOperator.Equal, 6);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, builder.Build());
        await using (var reader = command.ExecuteReader())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(6);
            await Assert.That(reader.Read()).IsFalse();
        }

        SetQuery(command, builder.HavingCount(WhereOperator.GreaterThan, 6).Build());
        await using var filtered = command.ExecuteReader();
        await Assert.That(filtered.Read()).IsFalse();
    }

    [Test]
    [Arguments(false, "EXISTS", "1")]
    [Arguments(true, "NOT EXISTS", "2")]
    public async Task CorrelatedExistsKeepsCorrelationOutsideOrConditions(bool negated, string keyword, string expectedRows)
    {
        var builder = Queries.CreateSelect<UserRow>().Select(user => user.Id)
            .Where(user => user.Id, WhereOperator.GreaterThan, 0);
        Action<ISelectQueryBuilder<DepartmentRow>> configure = subquery => subquery
            .Where(department => department.Name, WhereOperator.Equal, "Sales")
            .OrWhere(department => department.Name, WhereOperator.Equal, "Engineering");
        if (negated)
        {
            builder.WhereNotExists(configure, (user, department) => user.DepartmentId == department.Id);
        }
        else
        {
            builder.WhereExists(configure, (user, department) => department.Id == user.DepartmentId);
        }

        var query = builder.OrderBy(user => user.Id).Build();
        await Assert.That(query.Sql).IsEqualTo(
            $"SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" WHERE \"t0\".\"Id\" > @p0 AND {keyword} (SELECT 1 FROM \"Departments\" AS \"t0e0\" WHERE \"t0\".\"department_id\" = \"t0e0\".\"department_key\" AND (\"t0e0\".\"label\" = @p1 OR \"t0e0\".\"label\" = @p2)) ORDER BY \"t0\".\"Id\" ASC");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Name))).IsEqualTo("@p0,@p1,@p2");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Departments VALUES (10, 'Engineering', 100)";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = command.ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo(expectedRows);
    }

    [Test]
    public async Task CorrelatedExistsSupportsReversedNullableKeys()
    {
        var query = Queries.CreateSelect<NullableUserRow>().Select(user => user.Id)
            .WhereExists<DepartmentRow>(subquery => { }, (user, department) => department.Id == user.DepartmentId)
            .Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'Unknown')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = command.ExecuteReader();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    [Test]
    public async Task NestedExistsUsesIndependentScopesAndSnapshots()
    {
        ISelectQueryBuilder<DepartmentRow>? captured = null;
        var builder = Queries.CreateSelect<UserRow>().Select(user => user.Id)
            .Where(user => user.Id, WhereOperator.GreaterThan, 0)
            .Where(group => group
                .WhereExists<DepartmentRow>(subquery =>
                {
                    captured = subquery;
                    subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering")
                        .WhereExists<CompanyRow>(company => company.Where(row => row.Name, WhereOperator.Equal, "Example"),
                            (department, company) => department.CompanyId == company.Id);
                }, (user, department) => user.DepartmentId == department.Id)
                .OrWhereExists<UserRow>(subquery => subquery.Where(user => user.Id, WhereOperator.Equal, 2),
                    (outer, inner) => outer.Id == inner.Id))
            .Where(user => user.Name, WhereOperator.NotEqual, "Ada' OR 1=1 --")
            .OrderBy(user => user.Id);
        var query = builder.Build();
        captured!.Where(department => department.Id, WhereOperator.Equal, 999);
        await Assert.That(builder.Build().Sql).IsEqualTo(query.Sql);
        await Assert.That(query.Sql.Contains("FROM \"Companies\" AS \"t0e0e0\"")).IsTrue();
        await Assert.That(query.Sql.Contains("FROM \"Users\" AS \"t0e0\"")).IsTrue();
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("0,Engineering,Example,2,Ada' OR 1=1 --");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Name)))
            .IsEqualTo("@p0,@p1,@p2,@p3,@p4");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = command.ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
    }

    [Test]
    public async Task StringExistsSupportsQuotedAliasesAndColumnCorrelation()
    {
        var query = Queries.CreateSelect().From("Users", "outer\"u").Select("Id")
            .Where("Id", WhereOperator.GreaterThan, 0)
            .Where(group => group.WhereExists(subquery => subquery.From("Departments", "d")
                .WhereColumns("department_key", WhereOperator.Equal, "department_id", rightAlias: "outer\"u")
                .Where("label", WhereOperator.Equal, "Engineering")))
            .OrderBy("Id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"outer\"\"u\".\"Id\" FROM \"Users\" AS \"outer\"\"u\" WHERE \"outer\"\"u\".\"Id\" > @p0 AND (EXISTS (SELECT 1 FROM \"Departments\" AS \"d\" WHERE \"d\".\"department_key\" = \"outer\"\"u\".\"department_id\" AND \"d\".\"label\" = @p1)) ORDER BY \"outer\"\"u\".\"Id\" ASC");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = command.ExecuteReader();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    [Test]
    public async Task UncorrelatedExistsPreservesAggregateProjectionSemantics()
    {
        var query = Queries.CreateSelect<UserRow>().Select(user => user.Id)
            .WhereExists<DepartmentRow>(subquery => subquery.SelectCount()
                .Where(department => department.Id, WhereOperator.LessThan, 0))
            .WhereNotExists<DepartmentRow>(subquery => subquery
                .Where(department => department.Id, WhereOperator.LessThan, 0))
            .OrderBy(user => user.Id).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE EXISTS (SELECT COUNT(*) FROM \"Departments\" WHERE \"department_key\" < @p0) AND NOT EXISTS (SELECT 1 FROM \"Departments\" WHERE \"department_key\" < @p1) ORDER BY \"Id\" ASC");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = command.ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
    }

    [Test]
    public async Task OrExistsAndGroupedNegationCombineCorrectly()
    {
        var typed = Queries.CreateSelect<UserRow>().Select(user => user.Id)
            .Where(user => user.Id, WhereOperator.LessThan, 0)
            .OrWhereExists<DepartmentRow>(subquery => { })
            .OrderBy(user => user.Id).Build();
        var grouped = Queries.CreateSelect<UserRow>().Select(user => user.Id)
            .Where(group => group.Where(user => user.Id, WhereOperator.LessThan, 0)
                .OrWhereNotExists<DepartmentRow>(subquery => subquery.Where(row => row.Id, WhereOperator.LessThan, 0)))
            .OrderBy(user => user.Id).Build();
        var strings = Queries.CreateSelect().From("Users").Select("Id")
            .Where("Id", WhereOperator.LessThan, 0)
            .OrWhereNotExists(subquery => subquery.From("Departments").Where("department_key", WhereOperator.LessThan, 0))
            .OrderBy("Id").Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        foreach (var query in new[] { typed, grouped, strings })
        {
            SetQuery(command, query);
            await using var reader = command.ExecuteReader();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
        }
    }

    [Test]
    public async Task InvalidNewClausesDoNotPartiallyMutateBuilders()
    {
        var builder = Queries.CreateSelect().From("Users").Select("Id");
        await Assert.That(() => builder.GroupBy()).Throws<ArgumentException>();
        await Assert.That(() => builder.GroupBy("Id", "")).Throws<ArgumentException>();
        await Assert.That(() => builder.SelectAggregate(AggregateFunction.Sum)).Throws<ArgumentException>();
        await Assert.That(() => builder.SelectAggregate((AggregateFunction)999, "Id")).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.SelectCount(" ")).Throws<ArgumentException>();
        await Assert.That(() => builder.HavingCount(WhereOperator.GreaterThan, null)).Throws<ArgumentNullException>();
        await Assert.That(() => builder.From("Other", "")).Throws<ArgumentException>();
        await Assert.That(() => builder.WhereColumns("Id", WhereOperator.In, "Id")).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.WhereExists(subquery => { })).Throws<InvalidOperationException>();
        await Assert.That(() => builder.OrWhereNotExists(null!)).Throws<ArgumentNullException>();
        await Assert.That(builder.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");

        var typed = Queries.CreateSelect<UserRow>().Select(user => user.Id);
        await Assert.That(() => typed.GroupBy(user => user.Id, user => user.Name.Length)).Throws<ArgumentException>();
        await Assert.That(() => typed.WhereExists<DepartmentRow>(subquery => { },
            (user, department) => user.DepartmentId > department.Id)).Throws<ArgumentException>();
        await Assert.That(() => typed.WhereExists<DepartmentRow>(subquery =>
        {
            subquery.Where(department => department.Id, WhereOperator.Equal, 1);
            throw new InvalidOperationException("Callback failed.");
        }, (user, department) => user.DepartmentId == department.Id)).Throws<InvalidOperationException>();
        await Assert.That(typed.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select(user => user.Name)
            .GroupBy(user => user.DepartmentId).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select(user => user.Id).SelectCount().Build())
            .Throws<InvalidOperationException>();
    }

    private static SqliteConnection CreateAggregateDatabase()
    {
        var connection = CreateJoinDatabase();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO Users VALUES (3, 10, 'Linus'), (4, 10, 'Other'), (5, 99, 'Grace'), (6, 10, NULL)";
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
