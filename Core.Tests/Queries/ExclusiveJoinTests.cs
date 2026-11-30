// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using Core.Tests.Models;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Enums;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Gets or sets the ExclusiveJoinsReturnOnlyUnmatchedRowsIncludingNullKeys value.</summary>
    /// <param name="joinType">The join type value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="exclusion">The exclusion value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(JoinType.Left, "LEFT", "\"t1\".\"department_key\" IS NULL", "2:null,3:null")]
    [Arguments(JoinType.Right, "RIGHT", "\"t0\".\"department_id\" IS NULL", "null:NullDepartment,null:Sales")]
    [Arguments(JoinType.Full, "FULL", "(\"t0\".\"department_id\" IS NULL OR \"t1\".\"department_key\" IS NULL)", "2:null,3:null,null:NullDepartment,null:Sales")]
    public async Task ExclusiveJoinsReturnOnlyUnmatchedRowsIncludingNullKeys(
        JoinType joinType, string keyword, string exclusion, string expectedRows)
    {
        var query = Queries.CreateSelect<NullableUserRow>()
            .Select([user => user.Id])
            .Join<DepartmentRow>(
                joinType,
                (user, department) => department.Id == user.DepartmentId,
                JoinInclusivity.Exclusive)
            .Select<DepartmentRow>(department => department.Name)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            $"SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" {keyword} JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE {exclusion}");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'NullKey'); INSERT INTO Departments VALUES (NULL, 'NullDepartment', 100)";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add($"{(reader.IsDBNull(0) ? "null" : reader.GetInt32(0).ToString())}:{(reader.IsDBNull(1) ? "null" : reader.GetString(1))}");
        }

        await Assert.That(string.Join(",", rows.Order(StringComparer.Ordinal))).IsEqualTo(expectedRows);
    }

    /// <summary>Gets or sets the UserOrFiltersCannotBypassExclusiveJoinChecks value.</summary>
    /// <param name="filterBeforeJoin">The filter before join value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UserOrFiltersCannotBypassExclusiveJoinChecks(bool filterBeforeJoin)
    {
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id]);
        if (filterBeforeJoin)
        {
            builder.Where(user => user.Id, WhereOperator.Equal, 1);
        }

        builder.Join<DepartmentRow>(
            JoinType.Full,
            (user, department) => user.DepartmentId == department.Id,
            inclusivity: JoinInclusivity.Exclusive);
        if (!filterBeforeJoin)
        {
            builder.Where(user => user.Id, WhereOperator.Equal, 1);
        }

        var query = builder.Select<DepartmentRow>(department => department.Name)
            .OrWhere((DepartmentRow department) => department.Name, WhereOperator.Equal, "Sales").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" FULL JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE (\"t0\".\"department_id\" IS NULL OR \"t1\".\"department_key\" IS NULL) AND (\"t0\".\"Id\" = @p0 OR \"t1\".\"label\" = @p1)");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            SELECT
                "t0"."Id",
                "t1"."label"
            FROM "Users" AS "t0"
            FULL JOIN "Departments" AS "t1"
                ON "t0"."department_id" = "t1"."department_key"
            WHERE
                (
                    "t0"."department_id" IS NULL
                    OR "t1"."department_key" IS NULL
                )
                AND (
                    "t0"."Id" = 1
                    OR "t1"."label" = 'Sales'
                )
            """.ReplaceLineEndings(Environment.NewLine));
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.IsDBNull(0)).IsTrue();
        await Assert.That(reader.GetString(1)).IsEqualTo("Sales");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the ChainedExclusiveJoinsComposeWithAnd value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ChainedExclusiveJoinsComposeWithAnd()
    {
        var query = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Join<DepartmentRow>(
                JoinType.Left,
                (user, department) => user.DepartmentId == department.Id,
                JoinInclusivity.Exclusive)
            .Join<DepartmentRow, CompanyRow>(
                JoinType.Left,
                (department, company) => department.CompanyId == company.Id,
                JoinInclusivity.Exclusive)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" LEFT JOIN \"Companies\" AS \"t2\" ON \"t1\".\"CompanyId\" = \"t2\".\"Id\" WHERE \"t1\".\"department_key\" IS NULL AND \"t2\".\"Id\" IS NULL");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Departments SET CompanyId = 999 WHERE department_key = 10";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the ExclusiveJoinsInExistsKeepCorrelationAndScopedAliases value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ExclusiveJoinsInExistsKeepCorrelationAndScopedAliases()
    {
        var query = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereExists<DepartmentRow>(
                subquery => subquery
                    .Join<CompanyRow>(
                        JoinType.Left,
                        (department, company) => department.CompanyId == company.Id,
                        JoinInclusivity.Exclusive),
                (user, department) => user.DepartmentId == department.Id)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" WHERE EXISTS (SELECT 1 FROM \"Departments\" AS \"t0e0\" LEFT JOIN \"Companies\" AS \"t0e1\" ON \"t0e0\".\"CompanyId\" = \"t0e1\".\"Id\" WHERE \"t0e1\".\"Id\" IS NULL AND (\"t0\".\"department_id\" = \"t0e0\".\"department_key\"))");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Departments SET CompanyId = 999 WHERE department_key = 10";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the InvalidInclusivityDoesNotMutateJoinState value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidInclusivityDoesNotMutateJoinState()
    {
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id]);
        await Assert.That(() => builder.Join<DepartmentRow>(
            JoinType.Inner,
            (user, department) => user.DepartmentId == department.Id,
            JoinInclusivity.Exclusive)).Throws<ArgumentException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Cross, inclusivity: JoinInclusivity.Exclusive))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.Join<DepartmentRow>(
            JoinType.Left,
            (user, department) => user.DepartmentId == department.Id,
            (JoinInclusivity)999)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.Join<DepartmentRow>(JoinType.Left, inclusivity: JoinInclusivity.Exclusive))
            .Throws<ArgumentNullException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Select<DepartmentRow>(department => department.Name).Build()).Throws<InvalidOperationException>();
        var query = builder.Join<DepartmentRow>(
            JoinType.Left,
            (user, department) => user.DepartmentId == department.Id,
            JoinInclusivity.Inclusive).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\"");
    }
}
