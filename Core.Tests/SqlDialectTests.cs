using System.Globalization;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

namespace Core.Tests;

public sealed class SqlDialectTests
{
    [Test]
    public async Task InvalidParameterIndexReportsItsName()
    {
        await Assert.That(() => new SqliteDialect().GetParameterName(-1))
            .Throws<ArgumentOutOfRangeException>().WithParameterName("index");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BuiltInDialectsSupportInsertReturning(bool postgres)
    {
        ISqlDialect dialect = postgres ? new PostgreSqlDialect() : new SqliteDialect();
        var factory = new SelectQueryBuilder(dialect, new InMemoryQueryCache());
        var query = factory.CreateInsert<UserRow>().Value(user => user.Name, "Ada")
            .Returning(user => user.Id, user => user.Name).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"Users\" (\"Name\") VALUES (@p0) RETURNING \"Id\", \"Name\"");
    }

    [Test]
    public async Task CustomDialectWithoutReturningCapabilityRejectsReturning()
    {
        var factory = new SelectQueryBuilder(new CustomDialect(), new InMemoryQueryCache());
        var insert = factory.CreateInsert().Into("Users").Value("Name", "Ada").Returning("Id");
        await Assert.That(() => insert.Build()).Throws<NotSupportedException>();
    }

    [Test]
    public async Task CustomDialectControlsEveryExistingBuilder()
    {
        var dialect = new CustomDialect();
        var queries = BuildQueries(dialect);
        string[] expected =
        [
            "SELECT [Id] FROM [Users] WHERE EXISTS (SELECT 1 FROM [Departments] WHERE [label] = :value00)",
            "SELECT [Id] FROM [Users] WHERE EXISTS (SELECT 1 FROM [Departments] WHERE [label] = :value00)",
            "INSERT INTO [Users] ([Name]) VALUES (:value00)",
            "INSERT INTO [Users] ([Name]) VALUES (:value00)",
            "UPDATE [Users] SET [Name] = :value00",
            "UPDATE [Users] SET [Name] = :value00",
            "DELETE FROM [Users] WHERE [Name] = :value00",
            "DELETE FROM [Users] WHERE [Name] = :value00"
        ];
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Users (Id INTEGER PRIMARY KEY, Name TEXT); CREATE TABLE Departments (label TEXT); INSERT INTO Departments VALUES ('Ada')";
        command.ExecuteNonQuery();
        for (var index = 0; index < queries.Length; index++)
        {
            var query = queries[index];
            await Assert.That(query.Sql).IsEqualTo(expected[index]);
            await Assert.That(query.Parameters[0].Name).IsEqualTo(":value00");
            command.CommandText = query.Sql;
            command.Parameters.Clear();
            foreach (var parameter in query.Parameters)
            {
                command.Parameters.AddWithValue(parameter.Name, parameter.Value);
            }

            command.ExecuteNonQuery();
        }

        command.Parameters.Clear();
        command.CommandText = "SELECT COUNT(*) FROM Users";
        await Assert.That(Convert.ToInt64(command.ExecuteScalar())).IsEqualTo(0);
    }

    [Test]
    public async Task CustomDialectFlowsThroughJoinsGroupsNestedExistsAndPreviews()
    {
        var factory = new SelectQueryBuilder(new CustomDialect(), new InMemoryQueryCache());
        var query = factory.CreateSelect<UserRow>().Select(user => user.Name).SelectCount("Total")
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(group => group.Where(user => user.Id, WhereOperator.In, Enumerable.Range(1, 11).ToArray())
                .AndWhere(user => user.Name, WhereOperator.IsNotNull))
            .WhereExists<DepartmentRow>(subquery => subquery
                .Where(department => department.Name, WhereOperator.Equal, "Engineering")
                .WhereExists<UserRow>(inner => inner.Where(user => user.Name, WhereOperator.Equal, "Ada"),
                    (department, user) => department.Id == user.DepartmentId),
                (user, department) => user.DepartmentId == department.Id)
            .GroupBy(user => user.Name).HavingCount(WhereOperator.GreaterThan, 0).OrderBy(user => user.Name)
            .Build();
        await Assert.That(query.Sql.Contains(
            "[t0].[Name], COUNT(*) AS [Total] FROM [Users] AS [t0] LEFT JOIN [Departments] AS [t1] ON [t0].[department_id] = [t1].[department_key]")).IsTrue();
        await Assert.That(query.Sql.Contains("EXISTS (SELECT 1 FROM [Departments] AS [t0e0]")).IsTrue();
        await Assert.That(query.Sql.Contains("EXISTS (SELECT 1 FROM [Users] AS [t0e0e0]")).IsTrue();
        await Assert.That(query.Sql.Contains(
            "GROUP BY [t0].[Name] HAVING COUNT(*) > :value13 ORDER BY [t0].[Name] ASC")).IsTrue();
        await Assert.That(query.Parameters.Count).IsEqualTo(14);
        await Assert.That(query.Parameters[12].Name).IsEqualTo(":value12");
        await Assert.That(query.Parameters[12].Value).IsEqualTo("Ada");
        await Assert.That(query.ToString()!.Contains(":value")).IsFalse();
        await Assert.That(query.ToString()!.Contains("'Engineering'")).IsTrue();

        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
            CREATE TABLE Departments (department_key INTEGER, label TEXT);
            INSERT INTO Users VALUES (1, 10, 'Ada'), (2, 20, 'Other');
            INSERT INTO Departments VALUES (10, 'Engineering'), (20, 'Sales');
            """;
        command.ExecuteNonQuery();
        command.CommandText = query.Sql;
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        await using var reader = command.ExecuteReader();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(reader.GetInt32(1)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    [Test]
    public async Task CustomDialectSharesWriteParametersWithCorrelatedSubqueries()
    {
        var factory = new SelectQueryBuilder(new CustomDialect(), new InMemoryQueryCache());
        var query = factory.CreateUpdate<UserRow>().Set(user => user.Name, "Updated")
            .Where(user => user.Id, WhereOperator.Equal, 1)
            .Where(group => group.WhereExists<DepartmentRow>(
                subquery => subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                (user, department) => user.DepartmentId == department.Id))
            .Build();
        await Assert.That(query.Sql.StartsWith(
            "UPDATE [Users] SET [Name] = :value00 WHERE [Id] = :value01 AND")).IsTrue();
        await Assert.That(query.Sql.Contains("[label] = :value02")).IsTrue();
        await Assert.That(query.Parameters.Count).IsEqualTo(3);
        await Assert.That(query.Parameters[2].Name).IsEqualTo(":value02");
        await Assert.That(query.Parameters[2].Value).IsEqualTo("Engineering");
        await Assert.That(query.ToString()!.Contains(":value")).IsFalse();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
            CREATE TABLE Departments (department_key INTEGER, label TEXT);
            INSERT INTO Users VALUES (1, 10, 'Ada'), (2, 20, 'Other');
            INSERT INTO Departments VALUES (10, 'Engineering'), (20, 'Sales');
            """;
        command.ExecuteNonQuery();
        command.CommandText = query.Sql;
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
    }

    [Test]
    public async Task CustomDialectControlsSchemaTypesDefaultsKeysAndConstraintIdentifiers()
    {
        var dialect = new CustomDialect();
        var factory = new SelectQueryBuilder(dialect, new InMemoryQueryCache());
        var schema = factory.CreateTable().Table("Rows").IfNotExists()
            .Column("Id", ColumnType.Integer).PrimaryKey("Id").AutoIncrement("Id")
            .Column("Name", ColumnType.Text, nullable: false, length: 40).Default("Name", "Ada")
            .Column("Flag", ColumnType.Boolean, nullable: false).Default("Flag", true)
            .Column("ParentId", ColumnType.Integer).Default("ParentId", 1)
            .Unique("Name").ForeignKey(["ParentId"], "Parents", "Id").Build();
        await Assert.That(schema.Sql).IsEqualTo(
            "CREATE TABLE IF NOT EXISTS [Rows] ([Id] INTEGER PRIMARY KEY NOT NULL, [Name] VARCHAR(40) NOT NULL DEFAULT ('Ada'), [Flag] CUSTOM_INTEGER NOT NULL DEFAULT (TRUE), [ParentId] INTEGER DEFAULT (1), UNIQUE ([Name]), FOREIGN KEY ([ParentId]) REFERENCES [Parents] ([Id]))");
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON; CREATE TABLE Parents (Id INTEGER PRIMARY KEY); INSERT INTO Parents VALUES (1); " + schema.Sql
            + "; INSERT INTO Rows DEFAULT VALUES; SELECT Flag FROM Rows";
        await Assert.That(Convert.ToInt64(command.ExecuteScalar())).IsEqualTo(1);

        var typed = factory.CreateTable<UserRow>()
            .Column(user => user.Name, ColumnType.Text, nullable: false, length: 40)
            .Default(user => user.Name, "Ada").PrimaryKey(user => user.Id).AutoIncrement(user => user.Id)
            .Build();
        await Assert.That(typed.Sql).IsEqualTo(
            "CREATE TABLE [Users] ([Id] INTEGER PRIMARY KEY NOT NULL, [department_id] INTEGER NOT NULL, [Name] VARCHAR(40) NOT NULL DEFAULT ('Ada'))");
        var composite = factory.CreateTable().Table("Pair")
            .Column("A", ColumnType.Integer).Column("B", ColumnType.Integer).PrimaryKey("A", "B").Build();
        await Assert.That(composite.Sql).IsEqualTo(
            "CREATE TABLE [Pair] ([A] INTEGER NOT NULL, [B] INTEGER NOT NULL, PRIMARY KEY ([A], [B]))");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BothDialectsPreserveSqlAndParametersAcrossAllExistingBuilders(bool postgres)
    {
        ISqlDialect dialect = postgres ? new PostgreSqlDialect() : new SqliteDialect();
        var queries = BuildQueries(dialect);
        string[] expected =
        [
            "SELECT \"Id\" FROM \"Users\" WHERE EXISTS (SELECT 1 FROM \"Departments\" WHERE \"label\" = @p0)",
            "SELECT \"Id\" FROM \"Users\" WHERE EXISTS (SELECT 1 FROM \"Departments\" WHERE \"label\" = @p0)",
            "INSERT INTO \"Users\" (\"Name\") VALUES (@p0)",
            "INSERT INTO \"Users\" (\"Name\") VALUES (@p0)",
            "UPDATE \"Users\" SET \"Name\" = @p0",
            "UPDATE \"Users\" SET \"Name\" = @p0",
            "DELETE FROM \"Users\" WHERE \"Name\" = @p0",
            "DELETE FROM \"Users\" WHERE \"Name\" = @p0"
        ];
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(queries[index].Sql).IsEqualTo(expected[index]);
            await Assert.That(queries[index].Parameters.Count).IsEqualTo(1);
            await Assert.That(queries[index].Parameters[0].Name).IsEqualTo("@p0");
            await Assert.That(queries[index].Parameters[0].Value).IsEqualTo("Ada");
        }
    }

    [Test]
    public async Task FactoryRequiresDialectAndCache()
    {
        await Assert.That(() => new SelectQueryBuilder(null!, new InMemoryQueryCache())).Throws<ArgumentNullException>();
        await Assert.That(() => new SelectQueryBuilder(new SqliteDialect(), null!)).Throws<ArgumentNullException>();
    }

    private static IBuiltQuery[] BuildQueries(ISqlDialect dialect)
    {
        var factory = new SelectQueryBuilder(dialect, new InMemoryQueryCache());
        return
        [
            factory.CreateSelect<UserRow>().Select(user => user.Id)
                .WhereExists<DepartmentRow>(subquery => subquery.Where(row => row.Name, WhereOperator.Equal, "Ada"))
                .Build(),
            factory.CreateSelect().From("Users").Select("Id")
                .WhereExists(subquery => subquery.From("Departments").Where("label", WhereOperator.Equal, "Ada"))
                .Build(),
            factory.CreateInsert<UserRow>().Columns(user => user.Name).Values("Ada").Build(),
            factory.CreateInsert().Into("Users").Columns("Name").Values("Ada").Build(),
            factory.CreateUpdate<UserRow>().Set(user => user.Name, "Ada").AllowAllRows().Build(),
            factory.CreateUpdate().Table("Users").Set("Name", "Ada").AllowAllRows().Build(),
            factory.CreateDelete<UserRow>().Where(user => user.Name, WhereOperator.Equal, "Ada").Build(),
            factory.CreateDelete().From("Users").Where("Name", WhereOperator.Equal, "Ada").Build()
        ];
    }

    private sealed class CustomDialect : ISqlDialect
    {
        private readonly SqliteDialect _sqlite = new();

        public string QuoteIdentifier(string identifier)
        {
            return $"[{identifier.Replace("]", "]]")}]";
        }

        public string GetParameterName(int index)
        {
            return ":value" + index.ToString("D2", CultureInfo.InvariantCulture);
        }

        public string AutoIncrementClause
        {
            get { return "PRIMARY KEY"; }
        }

        public bool AutoIncrementIncludesPrimaryKey
        {
            get { return true; }
        }

        public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
        {
            return type switch
            {
                ColumnType.Text => $"VARCHAR({(length ?? 255).ToString(CultureInfo.InvariantCulture)})",
                ColumnType.Boolean => "CUSTOM_INTEGER",
                _ => _sqlite.GetColumnType(type, length, precision, scale)
            };
        }

        public string FormatLiteral(object? value)
        {
            return value is bool boolean
                ? (boolean ? "TRUE" : "FALSE")
                : _sqlite.FormatLiteral(value);
        }
    }
}
