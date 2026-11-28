using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;

namespace Core.Tests;

public sealed partial class SelectQueryBuilderTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MultiRowInsertPreservesMappingsNullsAndInputSnapshots(bool typed)
    {
        object?[] row = [7, "Ada' @p1"];
        IBuiltQuery query;
        if (typed)
        {
            var builder = Queries.CreateInsert<MappedRow>()
                .Columns(item => item.Id, item => item.Name).Values(row).Values(8, null);
            query = builder.Build();
            builder.Values(9, "Later");
        }
        else
        {
            var builder = Queries.CreateInsert().Into("mapped\"rows")
                .Columns("row_id", "display\"name").Values(row).Values(8, null);
            query = builder.Build();
            builder.Values(9, "Later");
        }

        row[1] = "Changed";
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"mapped\"\"rows\" (\"row_id\", \"display\"\"name\") VALUES (@p0, @p1), (@p2, @p3)");
        await Assert.That(query.ToString()).IsEqualTo(
            "INSERT INTO \"mapped\"\"rows\" (\"row_id\", \"display\"\"name\") VALUES (7, 'Ada'' @p1'), (8, NULL)");
        await Assert.That(query.Parameters.Count).IsEqualTo(4);
        await Assert.That(query.Parameters[3].Value).IsEqualTo(DBNull.Value);
        using var connection = CreateMappedWriteDatabase();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM \"mapped\"\"rows\"";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        command.CommandText = "SELECT row_id, \"display\"\"name\" FROM \"mapped\"\"rows\" ORDER BY row_id";
        using var reader = command.ExecuteReader();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(7);
        await Assert.That(reader.GetString(1)).IsEqualTo("Ada' @p1");
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(8);
        await Assert.That(reader.IsDBNull(1)).IsTrue();
        await Assert.That(reader.Read()).IsFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UpdateCombinesAssignmentsAndGroupedFilters(bool typed)
    {
        var query = typed
            ? Queries.CreateUpdate<MappedRow>()
                .Where(group => group.Where(row => row.Id, WhereOperator.Equal, 7)
                    .OrWhere(row => row.Id, WhereOperator.Equal, 8))
                .Set(row => row.Name, "Changed' @p0").Set(row => row.Id, 70)
                .AndWhere(row => row.Name, WhereOperator.IsNotNull).Build()
            : Queries.CreateUpdate().Table("mapped\"rows")
                .Where(group => group.Where("row_id", WhereOperator.Equal, 7)
                    .OrWhere("row_id", WhereOperator.Equal, 8))
                .Set("display\"name", "Changed' @p0").Set("row_id", 70)
                .AndWhere("display\"name", WhereOperator.IsNotNull).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "UPDATE \"mapped\"\"rows\" SET \"display\"\"name\" = @p0, \"row_id\" = @p1 WHERE (\"row_id\" = @p2 OR \"row_id\" = @p3) AND \"display\"\"name\" IS NOT NULL");
        await Assert.That(query.ToString()).IsEqualTo(
            "UPDATE \"mapped\"\"rows\" SET \"display\"\"name\" = 'Changed'' @p0', \"row_id\" = 70 WHERE (\"row_id\" = 7 OR \"row_id\" = 8) AND \"display\"\"name\" IS NOT NULL");
        using var connection = CreateMappedWriteDatabase();
        using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT row_id, \"display\"\"name\" FROM \"mapped\"\"rows\" ORDER BY row_id";
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add($"{reader.GetInt32(0)}:{(reader.IsDBNull(1) ? "null" : reader.GetString(1))}");
        }

        await Assert.That(string.Join(",", rows)).IsEqualTo("8:null,9:Other,70:Changed' @p0");
    }

    [Test]
    public async Task NullAssignmentsAreBoundAsDatabaseNull()
    {
        var query = Queries.CreateUpdate<PlainRow>().Set(row => row.Name, null)
            .Where(row => row.Id, WhereOperator.Equal, 1).Build();
        await Assert.That(query.Sql).IsEqualTo("UPDATE \"PlainRow\" SET \"Name\" = @p0 WHERE \"Id\" = @p1");
        await Assert.That(query.ToString()).IsEqualTo("UPDATE \"PlainRow\" SET \"Name\" = NULL WHERE \"Id\" = 1");
        using var connection = CreateJoinDatabase();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER, Name TEXT); INSERT INTO PlainRow VALUES (1, 'Ada'), (2, 'Grace')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT Name FROM PlainRow ORDER BY Id";
        using var reader = command.ExecuteReader();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.IsDBNull(0)).IsTrue();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Grace");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DeleteUsesOrGroupsAndNullPredicates(bool typed)
    {
        var query = typed
            ? Queries.CreateDelete<UserRow>().Where(user => user.Id, WhereOperator.Equal, 1)
                .OrWhere(group => group.Where(user => user.Name, WhereOperator.IsNull)
                    .AndWhere(user => user.Id, WhereOperator.GreaterThan, 2)).Build()
            : Queries.CreateDelete().From("Users").Where("Id", WhereOperator.Equal, 1)
                .OrWhere(group => group.Where("Name", WhereOperator.IsNull)
                    .AndWhere("Id", WhereOperator.GreaterThan, 2)).Build();
        await Assert.That(query.Sql).IsEqualTo("DELETE FROM \"Users\" WHERE \"Id\" = @p0 OR (\"Name\" IS NULL AND \"Id\" > @p1)");
        using var connection = CreateJoinDatabase();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, 99, NULL), (4, 99, 'Other')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        command.CommandText = "SELECT Id FROM Users ORDER BY Id";
        using var reader = command.ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("2,4");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesSupportCorrelatedExistsAndNotExists(bool typed)
    {
        var update = typed
            ? Queries.CreateUpdate<UserRow>().Set(user => user.Name, "Matched")
                .Where(group => group.WhereExists<DepartmentRow>(query =>
                    query.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                    (user, department) => user.DepartmentId == department.Id)).Build()
            : Queries.CreateUpdate().Table("Users").Set("Name", "Matched")
                .Where(group => group.WhereExists(query => query.From("Departments", "d")
                    .WhereColumns("department_key", WhereOperator.Equal, "department_id", rightAlias: "Users")
                    .Where("label", WhereOperator.Equal, "Engineering"))).Build();
        var delete = typed
            ? Queries.CreateDelete<UserRow>()
                .Where(group => group.WhereNotExists<DepartmentRow>(query => { },
                    (user, department) => user.DepartmentId == department.Id)).Build()
            : Queries.CreateDelete().From("Users")
                .Where(group => group.WhereNotExists(query => query.From("Departments", "d")
                    .WhereColumns("department_key", WhereOperator.Equal, "department_id", rightAlias: "Users"))).Build();
        await Assert.That(update.Parameters[0].Value).IsEqualTo("Matched");
        await Assert.That(update.Parameters[1].Value).IsEqualTo("Engineering");
        using var connection = CreateJoinDatabase();
        using var command = connection.CreateCommand();
        SetQuery(command, update);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        SetQuery(command, delete);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        command.CommandText = "SELECT Id, Name FROM Users";
        using var reader = command.ExecuteReader();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.GetString(1)).IsEqualTo("Matched");
        await Assert.That(reader.Read()).IsFalse();
    }

    [Test]
    public async Task UnfilteredWritesRequireExplicitOptInAndKeepExistingFilters()
    {
        var update = Queries.CreateUpdate<UserRow>().Set(user => user.Name, "All");
        var delete = Queries.CreateDelete<UserRow>();
        await Assert.That(() => update.Build()).Throws<InvalidOperationException>();
        await Assert.That(() => delete.Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateUpdate().Table("Users").Set("Name", "All").Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateDelete().From("Users").Build()).Throws<InvalidOperationException>();
        using var connection = CreateJoinDatabase();
        using var command = connection.CreateCommand();
        SetQuery(command, Queries.CreateUpdate().Table("Users").Set("Name", "One")
            .Where("Id", WhereOperator.Equal, 1).AllowAllRows().Build());
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
        SetQuery(command, update.AllowAllRows().Build());
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
        SetQuery(command, delete.AllowAllRows().Build());
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(2);
    }

    [Test]
    public async Task InvalidWriteInputsDoNotAddPartialColumnsAssignmentsOrFilters()
    {
        var insert = Queries.CreateInsert().Into("Users").Columns("Id");
        await Assert.That(() => insert.Columns("Name", "Id")).Throws<ArgumentException>();
        await Assert.That(() => insert.Values()).Throws<ArgumentException>();
        await Assert.That(() => insert.Values(null!)).Throws<ArgumentNullException>();
        await Assert.That(insert.Values(1).Build().Sql).IsEqualTo("INSERT INTO \"Users\" (\"Id\") VALUES (@p0)");
        var mismatched = Queries.CreateInsert().Into("Users").Values(1, "Ada").Columns("Id");
        await Assert.That(() => mismatched.Build()).Throws<InvalidOperationException>();
        await Assert.That(mismatched.Columns("Name").Build().Parameters.Count).IsEqualTo(2);
        await Assert.That(() => Queries.CreateInsert().Columns("Id").Values(1).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateInsert<UserRow>().Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateInsert<MappedRow>().Columns(row => row.Ignored)).Throws<ArgumentException>();

        var update = Queries.CreateUpdate<MappedRow>().Set(row => row.Id, 70);
        await Assert.That(() => update.Set(row => row.Id, 80)).Throws<ArgumentException>();
        await Assert.That(() => update.Set(row => row.Ignored, "Ignored")).Throws<ArgumentException>();
        await Assert.That(() => update.Where(group => { })).Throws<ArgumentException>();
        await Assert.That(() => update.Where(group =>
        {
            group.Where(row => row.Id, WhereOperator.Equal, 7);
            throw new InvalidOperationException("Callback failed.");
        })).Throws<InvalidOperationException>();
        await Assert.That(() => update.Build()).Throws<InvalidOperationException>();
        await Assert.That(update.Where(row => row.Id, WhereOperator.Equal, 7).Build().ToString())
            .IsEqualTo("UPDATE \"mapped\"\"rows\" SET \"row_id\" = 70 WHERE \"row_id\" = 7");
        await Assert.That(() => Queries.CreateUpdate<UserRow>().Where(user => user.Id, WhereOperator.Equal, 1).Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateDelete().AllowAllRows().Build()).Throws<InvalidOperationException>();
        var delete = Queries.CreateDelete<MappedRow>();
        await Assert.That(() => delete.Where(row => row.Ignored, WhereOperator.Equal, "Ignored")).Throws<ArgumentException>();
        await Assert.That(() => delete.Where(row => row.Name.Length, WhereOperator.Equal, 1)).Throws<ArgumentException>();
        await Assert.That(() => delete.Build()).Throws<InvalidOperationException>();
    }

    private static SqliteConnection CreateMappedWriteDatabase()
    {
        var connection = CreateJoinDatabase();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE "mapped""rows" (row_id INTEGER, "display""name" TEXT);
                INSERT INTO "mapped""rows" VALUES (7, 'Ada'), (8, NULL), (9, 'Other');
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
}
