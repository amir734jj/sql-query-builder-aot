// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Dialects;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Core.Tests.Models;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Interfaces.Output;

/// <summary>Gets or sets the SqlDialectTests value.</summary>
public sealed class SqlDialectTests
{
    /// <summary>Checks mapped and name-based JSON selections, rendering, and cached parameter rebinding.</summary>
    /// <param name="dialectIndex">The built-in dialect to use.</param>
    /// <param name="cached">Whether SQL shapes are cached.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    [Arguments(3, false)]
    [Arguments(3, true)]
    public async Task JsonTextSelectionsUseDialectSyntaxAndMappedColumns(int dialectIndex, bool cached)
    {
        ISqlDialect dialect = dialectIndex switch
        {
            0 => new SqliteDialect(),
            1 => new PostgreSqlDialect(),
            2 => new MySqlDialect(),
            3 => new MariaDbDialect(),
            _ => throw new ArgumentOutOfRangeException(nameof(dialectIndex)),
        };
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(dialect, cache);
        const string path = "$.customer.items[0].name";
        var typed = factory.CreateSelect<MappedRow>().SelectJsonText(row => row.Name, path, "value\"name")
            .Where(row => row.Id, WhereOperator.Equal, 1).Build();
        var untyped = factory.CreateSelect().SelectJsonText("display\"name", path, "value\"name")
            .From("mapped\"rows").Where("row_id", WhereOperator.Equal, 1).Build();
        var column = dialectIndex >= 2 ? "`display\"name`" : "\"display\"\"name\"";
        var expression = dialectIndex switch
        {
            0 => $"CASE json_type({column}, '$.customer.items[0].name') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false' "
                + $"ELSE CAST(json_extract({column}, '$.customer.items[0].name') AS TEXT) END",
            1 => $"{column} #>> '{{customer,items,0,name}}'",
            _ => $"CASE JSON_TYPE(JSON_EXTRACT({column}, '$.customer.items[0].name')) WHEN 'NULL' THEN NULL "
                + $"ELSE JSON_UNQUOTE(JSON_EXTRACT({column}, '$.customer.items[0].name')) END",
        };
        var expected = dialectIndex >= 2
            ? $"SELECT {expression} AS `value\"name` FROM `mapped\"rows` WHERE `row_id` = @p0"
            : $"SELECT {expression} AS \"value\"\"name\" FROM \"mapped\"\"rows\" WHERE \"row_id\" = @p0";
        await Assert.That(typed.Sql).IsEqualTo(expected);
        await Assert.That(untyped.Sql).IsEqualTo(expected);
        var repeated = factory.CreateSelect<MappedRow>().SelectJsonText(row => row.Name, path, "value\"name")
            .Where(row => row.Id, WhereOperator.Equal, 2).Build();
        await Assert.That(repeated.Sql).IsEqualTo(typed.Sql);
        await Assert.That(repeated.Parameters.Count).IsEqualTo(1);
        await Assert.That(repeated.Parameters[0].Value).IsEqualTo(2);
        await Assert.That(typed.Parameters[0].Value).IsEqualTo(1);
        if (cached)
        {
            await Assert.That(ReferenceEquals(typed.Sql, repeated.Sql)).IsTrue();
        }
    }

    /// <summary>Executes JSON text extraction for scalar, missing, null, object, and array values.</summary>
    /// <param name="path">The selected JSON path.</param>
    /// <param name="expected">The expected extracted text, or null for SQL NULL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("$.customer.items[0].name", "A \"quoted\" \\ name\nnext")]
    [Arguments("$.integer", "42")]
    [Arguments("$.fraction", "1.25")]
    [Arguments("$.truth", "true")]
    [Arguments("$.falsehood", "false")]
    [Arguments("$.nullValue", null)]
    [Arguments("$.missing", null)]
    [Arguments("$.nullString", "null")]
    [Arguments("$.array[1]", "two")]
    [Arguments("$.array[0]", "1")]
    [Arguments("$.array[5]", null)]
    [Arguments("$.array[2147483647]", null)]
    [Arguments("$.array", "[1,\"two\"]")]
    [Arguments("$.object", "{\"x\":1}")]
    public async Task SqliteJsonTextReturnsTextAndPreservesNullSemantics(string path, string? expected)
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE PlainRow (Id INTEGER, Name TEXT); INSERT INTO PlainRow VALUES (1, @json), (2, NULL)";
        command.Parameters.AddWithValue("@json", """
            {"customer":{"items":[{"name":"A \"quoted\" \\ name\nnext"}]},"integer":42,"fraction":1.25,"truth":true,"falsehood":false,"nullValue":null,"nullString":"null","array":[1,"two"],"object":{"x":1}}
            """);
        command.ExecuteNonQuery();
        command.Parameters.Clear();
        var query = factory.CreateSelect<PlainRow>().SelectJsonText(row => row.Name, path, "Value").OrderBy(row => row.Id).Build();
        command.CommandText = query.Sql;
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        if (expected is null)
        {
            await Assert.That(reader.IsDBNull(0)).IsTrue();
        }
        else
        {
            await Assert.That(reader.GetValue(0)).IsEqualTo(expected);
        }

        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.IsDBNull(0)).IsTrue();
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Checks invalid paths fail atomically instead of becoming SQL or being silently ignored.</summary>
    /// <param name="path">An invalid or unsupported path.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("customer.name")]
    [Arguments("$.")]
    [Arguments("$..name")]
    [Arguments("$.1name")]
    [Arguments("$.*")]
    [Arguments("$[")]
    [Arguments("$[]")]
    [Arguments("$[-1]")]
    [Arguments("$[01]")]
    [Arguments("$[2147483648]")]
    [Arguments("$[0")]
    [Arguments("$[0]name")]
    [Arguments("$['name']")]
    [Arguments("$[0:1]")]
    [Arguments("$.name'; DROP TABLE Events; --")]
    [Arguments("$.name\\other")]
    public async Task JsonTextRejectsInvalidPathsWithoutChangingSelections(string path)
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var untyped = factory.CreateSelect().Select("Id").From("PlainRow");
        var typed = factory.CreateSelect<PlainRow>().Select([row => row.Id]);
        await Assert.That(() => untyped.SelectJsonText("Name", path, "Value")).Throws<ArgumentException>().WithParameterName("path");
        await Assert.That(() => typed.SelectJsonText(row => row.Name, path, "Value")).Throws<ArgumentException>().WithParameterName("path");
        await Assert.That(untyped.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"PlainRow\"");
        await Assert.That(typed.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"PlainRow\"");
        await Assert.That(() => new PostgreSqlDialect().FormatJsonText("\"Name\"", path))
            .Throws<ArgumentException>().WithParameterName("path");
    }

    /// <summary>Checks JSON argument guards and explicit rejection by dialects without the capability.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonTextRejectsInvalidArgumentsAndUnsupportedDialects()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = factory.CreateSelect().Select("Id").From("PlainRow");
        await Assert.That(() => query.SelectJsonText(null!, "$", "Value")).Throws<ArgumentNullException>().WithParameterName("column");
        await Assert.That(() => query.SelectJsonText(" ", "$", "Value")).Throws<ArgumentException>().WithParameterName("column");
        await Assert.That(() => query.SelectJsonText("Name", null!, "Value")).Throws<ArgumentNullException>().WithParameterName("path");
        await Assert.That(() => query.SelectJsonText("Name", "$", null!)).Throws<ArgumentNullException>().WithParameterName("alias");
        await Assert.That(() => query.SelectJsonText("Name", "$", " ")).Throws<ArgumentException>().WithParameterName("alias");
        await Assert.That(() => query.SelectJsonText("Name", "$", "Value", " ")).Throws<ArgumentException>().WithParameterName("sourceAlias");
        await Assert.That(() => factory.CreateSelect<PlainRow>().SelectJsonText(null!, "$", "Value")).Throws<ArgumentNullException>();
        var custom = new SqlQueryBuilder(new CustomDialect());
        await Assert.That(() => custom.CreateSelect().SelectJsonText("Name", "$", "Value"))
            .Throws<NotSupportedException>().WithMessage("The SQL dialect does not support JSON text extraction.");
        await Assert.That(() => custom.CreateSelect<PlainRow>().SelectJsonText(row => row.Name, "$", "Value"))
            .Throws<NotSupportedException>();
        await Assert.That(query.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"PlainRow\"");
        await Assert.That(() => custom.CreateInsert().Into("PlainRow").ValueJson("Name", "{}")).Throws<NotSupportedException>();
        await Assert.That(() => custom.CreateUpdate<PlainRow>().SetJson(row => row.Name, "{}")).Throws<NotSupportedException>();
        await Assert.That(() => custom.CreateUpdate().Table("PlainRow").SetJsonPath("Name", "$.name", "\"Ada\"")).Throws<NotSupportedException>();
        await Assert.That(() => custom.CreateSelect().Select("Id").From("PlainRow")
            .WhereJsonText("Name", "$.name", WhereOperator.Equal, "Ada")).Throws<NotSupportedException>();
    }

    /// <summary>Checks custom dialects can own arithmetic projection rendering through the capability contract.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CustomDialectOwnsArithmeticProjectionRendering()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
        var query = factory.CreateSelect<PlainRow>()
            .Select(row => row.Name!.ToUpper(), alias: "UpperName").Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT CUSTOM_UPPER([Name]) AS [UpperName] FROM [PlainRow]");
    }

    /// <summary>Rejects arithmetic operators not declared by a custom dialect before rendering.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CustomDialectRejectsUnsupportedProjectionAndPredicateArithmetic()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
        await Assert.That(() => factory.CreateSelect<PlainRow>().Select(row => row.Id / 2, "Half"))
            .Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateSelect<PlainRow>().Where(row => row.Id / 2 > 0))
            .Throws<NotSupportedException>();
    }

    /// <summary>Requires custom dialects to explicitly opt in to CTE and UNION rendering.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CustomDialectRejectsUnclaimedCteAndUnionSyntax()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
        var union = factory.CreateSelect().Select("Id").From("Rows")
            .Union(branch => branch.Select("Id").From("Other"));
        var cte = factory.CreateSelect()
            .With("SourceRows", source => source.Select("Id").From("Rows"))
            .Select("Id")
            .From("SourceRows");

        await Assert.That(() => union.Build()).Throws<NotSupportedException>();
        await Assert.That(() => cte.Build()).Throws<NotSupportedException>();
    }

    /// <summary>Checks a new dialect can opt into core rendering features through capabilities.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectDeclaresConflictAndCacheCapabilities()
    {
        var dialect = new CapableCustomDialect();
        var factory = new SqlQueryBuilder(dialect);
        var first = factory.CreateInsert().Into("Users").Value("Id", 1).Value("Name", "Ada")
            .OnDuplicateKeyUpdate().SetFromInserted("Name").Build();
        var second = factory.CreateInsert().Into("Users").Value("Id", 2).Value("Name", "Grace")
            .OnDuplicateKeyUpdate().SetFromInserted("Name").Build();

        await Assert.That(first.Sql).IsEqualTo(
            "INSERT INTO [Users] ([Id], [Name]) VALUES (:value00, :value01) ON DUPLICATE KEY UPDATE [Name] = VALUES([Name])");
        await Assert.That(ReferenceEquals(first.Sql, second.Sql)).IsTrue();
        await Assert.That(second.Parameters[0].Value).IsEqualTo(2);
        await Assert.That(second.Parameters[1].Value).IsEqualTo("Grace");
    }

    /// <summary>Checks paths, aliases, and plain selections have independent cached SQL shapes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonTextPathsAndAliasesHaveIndependentCacheEntries()
    {
        var cache = new MemoryQueryCache();
        var factory = new SqlQueryBuilder(new PostgreSqlDialect(), cache);
        var initial = factory.CreateSelect().SelectJsonText("Name", "$.first", "Value").From("PlainRow").Build();
        var otherPath = factory.CreateSelect().SelectJsonText("Name", "$.second", "Value").From("PlainRow").Build();
        var otherAlias = factory.CreateSelect().SelectJsonText("Name", "$.first", "Other").From("PlainRow").Build();
        var plain = factory.CreateSelect().Select("Name").From("PlainRow").Build();
        var root = factory.CreateSelect().SelectJsonText("Name", "$", "Value").From("PlainRow").Build();
        var sqlite = new SqlQueryBuilder(new SqliteDialect(), cache).CreateSelect()
            .SelectJsonText("Name", "$.first", "Value").From("PlainRow").Build();
        await Assert.That(initial.Sql).IsEqualTo("SELECT \"Name\" #>> '{first}' AS \"Value\" FROM \"PlainRow\"");
        await Assert.That(otherPath.Sql).IsEqualTo("SELECT \"Name\" #>> '{second}' AS \"Value\" FROM \"PlainRow\"");
        await Assert.That(otherAlias.Sql).IsEqualTo("SELECT \"Name\" #>> '{first}' AS \"Other\" FROM \"PlainRow\"");
        await Assert.That(plain.Sql).IsEqualTo("SELECT \"Name\" FROM \"PlainRow\"");
        await Assert.That(root.Sql).IsEqualTo("SELECT \"Name\" #>> '{}' AS \"Value\" FROM \"PlainRow\"");
        await Assert.That(sqlite.Sql).IsEqualTo(
            "SELECT CASE json_type(\"Name\", '$.first') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false' "
            + "ELSE CAST(json_extract(\"Name\", '$.first') AS TEXT) END AS \"Value\" FROM \"PlainRow\"");
    }

    /// <summary>Checks JSON projections work through joins and scalar or derived subqueries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonTextSelectionsQualifyJoinedColumnsAndComposeWithSubqueries()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var typed = factory.CreateSelect<PlainRow>().SelectJsonText<MappedRow>(row => row.Name, "$.name", "Name")
            .Join<MappedRow>(JoinType.Inner, (row, mapped) => row.Id == mapped.Id).Build();
        var untyped = factory.CreateSelect().SelectJsonText("display\"name", "$.name", "Name", sourceAlias: "m")
            .From("PlainRow", "p").JoinSubquery(
                JoinType.Inner,
                inner => inner.Select("row_id", "display\"name").From("mapped\"rows"),
                "m",
                leftColumn: "Id",
                rightColumn: "row_id").Build();
        await Assert.That(typed.Sql).IsEqualTo(
            "SELECT \"t1\".\"display\"\"name\" #>> '{name}' AS \"Name\" FROM \"PlainRow\" AS \"t0\" "
            + "INNER JOIN \"mapped\"\"rows\" AS \"t1\" ON \"t0\".\"Id\" = \"t1\".\"row_id\"");
        await Assert.That(untyped.Sql).IsEqualTo(
            "SELECT \"m\".\"display\"\"name\" #>> '{name}' AS \"Name\" FROM \"PlainRow\" AS \"p\" "
            + "INNER JOIN (SELECT \"row_id\", \"display\"\"name\" FROM \"mapped\"\"rows\") AS \"m\" ON \"p\".\"Id\" = \"m\".\"row_id\"");
        var derived = factory.CreateSelect().Select("Value")
            .FromSubquery(inner => inner.SelectJsonText("Name", "$.name", "Value").From("PlainRow"), "j").Build();
        await Assert.That(derived.Sql).IsEqualTo(
            "SELECT \"j\".\"Value\" FROM (SELECT \"Name\" #>> '{name}' AS \"Value\" FROM \"PlainRow\") AS \"j\"");
        var scalar = factory.CreateSelect().SelectSubquery(
            inner => inner.SelectJsonText("Name", "$[0]", "Value").From("PlainRow").Where("Id", WhereOperator.Equal, 1), "Value")
            .From("PlainRow").Where("Id", WhereOperator.Equal, 2).Build();
        await Assert.That(scalar.Sql).IsEqualTo(
            "SELECT (SELECT \"Name\" #>> '{0}' AS \"Value\" FROM \"PlainRow\" WHERE \"Id\" = @p0) "
            + "AS \"Value\" FROM \"PlainRow\" WHERE \"Id\" = @p1");
        await Assert.That(scalar.Parameters[0].Value).IsEqualTo(1);
        await Assert.That(scalar.Parameters[1].Value).IsEqualTo(2);
        await Assert.That(() => factory.CreateSelect<PlainRow>()
            .SelectJsonText<MappedRow>(row => row.Name, "$", "Value").Build()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks PostgreSQL renders write RETURNING with both public APIs.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PostgreSqlSupportsUpdateAndDeleteReturning(bool typed)
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var update = typed
            ? factory.CreateUpdate<PlainRow>().Set(row => row.Name, "Changed").Where(row => row.Id, WhereOperator.Equal, 1)
                .Returning(row => row.Id, row => row.Name).Build()
            : factory.CreateUpdate().Table("PlainRow").Set("Name", "Changed").Where("Id", WhereOperator.Equal, 1)
                .Returning("Id", "Name").Build();
        var delete = typed
            ? factory.CreateDelete<PlainRow>().Where(row => row.Id, WhereOperator.Equal, 1).Returning(row => row.Id).Build()
            : factory.CreateDelete().From("PlainRow").Where("Id", WhereOperator.Equal, 1).Returning("Id").Build();
        await Assert.That(update.Sql).IsEqualTo(
            "UPDATE \"PlainRow\" SET \"Name\" = @p0 WHERE \"Id\" = @p1 RETURNING \"Id\", \"Name\"");
        await Assert.That(delete.Sql).IsEqualTo("DELETE FROM \"PlainRow\" WHERE \"Id\" = @p0 RETURNING \"Id\"");
    }

    /// <summary>Checks unsupported dialects reject write RETURNING without breaking ordinary writes.</summary>
    /// <param name="mysql">Whether to use MySQL instead of a custom dialect.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UnsupportedDialectsRejectUpdateAndDeleteReturning(bool mysql)
    {
        ISqlDialect dialect = mysql ? new MySqlDialect() : new CustomDialect();
        var factory = new SqlQueryBuilder(dialect);
        var update = factory.CreateUpdate<PlainRow>().Set(row => row.Name, "Changed").AllowAllRows();
        var delete = factory.CreateDelete().From("PlainRow").AllowAllRows();
        await Assert.That(update.Build().Parameters.Count).IsEqualTo(1);
        await Assert.That(delete.Build().Parameters.Count).IsEqualTo(0);
        update.Returning(row => row.Id);
        delete.Returning("Id");
        await Assert.That(() => update.Build()).Throws<NotSupportedException>()
            .WithMessage("The SQL dialect does not support UPDATE RETURNING.");
        await Assert.That(() => delete.Build()).Throws<NotSupportedException>()
            .WithMessage("The SQL dialect does not support DELETE RETURNING.");
    }

    /// <summary>Gets or sets the MySqlMapsPortableColumnTypes value.</summary>
    /// <param name="type">The type value.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(ColumnType.SmallInt, "SMALLINT")]
    [Arguments(ColumnType.Integer, "INTEGER")]
    [Arguments(ColumnType.BigInt, "BIGINT")]
    [Arguments(ColumnType.Real, "FLOAT")]
    [Arguments(ColumnType.Double, "DOUBLE")]
    [Arguments(ColumnType.Boolean, "BOOLEAN")]
    [Arguments(ColumnType.Text, "TEXT")]
    [Arguments(ColumnType.Binary, "BLOB")]
    [Arguments(ColumnType.Date, "DATE")]
    [Arguments(ColumnType.Time, "TIME(6)")]
    [Arguments(ColumnType.Timestamp, "DATETIME(6)")]
    public async Task MySqlMapsPortableColumnTypes(ColumnType type, string expected)
    {
        await Assert.That(new MySqlDialect().GetColumnType(type)).IsEqualTo(expected);
    }

    /// <summary>Gets or sets the MySqlRejectsUnsupportedLengthsAndLiterals value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MySqlRejectsUnsupportedLengthsAndLiterals()
    {
        var dialect = new MySqlDialect();
        await Assert.That(() => dialect.GetColumnType(ColumnType.Text, length: 65536))
            .Throws<ArgumentOutOfRangeException>().WithParameterName("length");
        await Assert.That(dialect.GetColumnType(ColumnType.Text, length: 65535)).IsEqualTo("VARCHAR(65535)");
        await Assert.That(() => dialect.SupportsJoin((JoinType)999)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(dialect.FormatLiteral('A')).IsEqualTo("CONVERT(X'41' USING utf8mb4)");
        await Assert.That(() => dialect.FormatLiteral(DateTimeOffset.UtcNow)).Throws<NotSupportedException>();
        await Assert.That(() => dialect.FormatLiteral(TimeSpan.Zero)).Throws<NotSupportedException>();
        await Assert.That(() => dialect.FormatLiteral("\ud800")).Throws<System.Text.EncoderFallbackException>();
    }

    /// <summary>Gets or sets the SqliteFormatsOffsetAndIntervalDefaults value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SqliteFormatsOffsetAndIntervalDefaults()
    {
        var dialect = new SqliteDialect();
        var offset = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5));
        await Assert.That(dialect.FormatLiteral(offset)).IsEqualTo("'2026-01-02T03:04:05.0000000-05:00'");
        await Assert.That(dialect.FormatLiteral(TimeSpan.FromMinutes(90))).IsEqualTo("'01:30:00'");
        await Assert.That(dialect.FormatLiteral('\'')).IsEqualTo("''''");
        await Assert.That(dialect.FormatLiteral(0.5f)).IsEqualTo("0.5");
        await Assert.That(new PostgreSqlDialect().FormatLiteral('\'')).IsEqualTo("''''");
    }

    /// <summary>Checks shared MySQL-family syntax flows through typed and string builders.</summary>
    /// <param name="mariaDb">Whether to use MariaDB.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MySqlFamilyDialectsRenderQueriesAcrossBuilders(bool mariaDb)
    {
        ISqlDialect dialect = mariaDb ? new MariaDbDialect() : new MySqlDialect();
        var queries = BuildQueries(dialect);
        string[] expected =
        [
            "SELECT `Id` FROM `Users` WHERE EXISTS (SELECT 1 FROM `Departments` WHERE `label` = @p0)",
            "SELECT `Id` FROM `Users` WHERE EXISTS (SELECT 1 FROM `Departments` WHERE `label` = @p0)",
            "INSERT INTO `Users` (`Name`) VALUES (@p0)",
            "INSERT INTO `Users` (`Name`) VALUES (@p0)",
            "UPDATE `Users` SET `Name` = @p0",
            "UPDATE `Users` SET `Name` = @p0",
            "DELETE FROM `Users` WHERE `Name` = @p0",
            "DELETE FROM `Users` WHERE `Name` = @p0",
        ];
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Users (Id INTEGER PRIMARY KEY, Name TEXT); CREATE TABLE Departments (label TEXT); INSERT INTO Departments VALUES ('Ada')";
        command.ExecuteNonQuery();
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(queries[index].Sql).IsEqualTo(expected[index]);
            await Assert.That(queries[index].Parameters[0].Value).IsEqualTo("Ada");
            command.CommandText = queries[index].Sql;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("@p0", "Ada");
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Gets or sets the MySqlRejectsUnsupportedFeaturesWithoutMutatingQueries value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MySqlRejectsUnsupportedFeaturesWithoutMutatingQueries()
    {
        var factory = new SqlQueryBuilder(new MySqlDialect());
        var select = factory.CreateSelect<UserRow>().Select([user => user.Id]);
        await Assert.That(() => select.Join<DepartmentRow>(
            JoinType.Full,
            (user, department) => user.DepartmentId == department.Id)).Throws<NotSupportedException>();
        await Assert.That(select.Join<DepartmentRow>(
            JoinType.Left,
            (user, department) => user.DepartmentId == department.Id).Build().Sql.Contains("LEFT JOIN")).IsTrue();
        await Assert.That(() => factory.CreateInsert<UserRow>().Value(user => user.Name, "Ada")
            .Returning(user => user.Id).Build()).Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateTable().Table("T").Column("Name", ColumnType.Text)
            .Unique("Name").Build()).Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateTable().Table("T").Column("Data", ColumnType.Binary)
            .PrimaryKey("Data").Build()).Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the MySqlSupportsJoinedAndProjectedQueries value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task MySqlSupportsJoinedAndProjectedQueries()
    {
        var factory = new SqlQueryBuilder(new MySqlDialect());
        var joined = factory.CreateSelect<UserRow>().Select([user => user.Id])
            .Select<DepartmentRow>(department => department.Name)
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(user => user.Id, WhereOperator.Equal, 1).Build();
        await Assert.That(joined.Sql).IsEqualTo(
            "SELECT `t0`.`Id`, `t1`.`label` FROM `Users` AS `t0` LEFT JOIN `Departments` AS `t1` ON `t0`.`department_id` = `t1`.`department_key` WHERE `t0`.`Id` = @p0");
        var projected = factory.CreateSelect<UserRow>()
            .Select(user => new { Name = user.Name, NextId = user.Id + 1 })
            .Where(item => item.NextId, WhereOperator.GreaterThan, 2)
            .Select(item => item.Name).Build();
        await Assert.That(projected.Sql).IsEqualTo(
            "SELECT `projection`.`Name` FROM (SELECT `Name` AS `Name`, (`Id` + @p0) AS `NextId` FROM `Users`) AS `projection` WHERE `projection`.`NextId` > @p1");
    }

    /// <summary>Gets or sets the MySqlSchemaUsesSafeLiteralsAndCompatibleTypes value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MySqlSchemaUsesSafeLiteralsAndCompatibleTypes()
    {
        var factory = new SqlQueryBuilder(new MySqlDialect());
        var schema = factory.CreateTable().Table("a`table")
            .Column("Id", ColumnType.Integer).PrimaryKey("Id").AutoIncrement("Id")
            .Column("Name", ColumnType.Text, length: 40).Default("Name", "O'Brien\\x")
            .Column("Amount", ColumnType.Decimal, precision: 12, scale: 2).Default("Amount", 1.5m)
            .Column("Data", ColumnType.Binary).Default("Data", new byte[] { 0, 255 })
            .Column("Stamp", ColumnType.Timestamp).Default("Stamp", new DateTime(2026, 1, 2, 3, 4, 5))
            .Unique("Name").Build();
        await Assert.That(schema.Sql).IsEqualTo(
            "CREATE TABLE `a``table` (`Id` INTEGER AUTO_INCREMENT NOT NULL, `Name` VARCHAR(40) DEFAULT (CONVERT(X'4F27427269656E5C78' USING utf8mb4)), `Amount` DECIMAL(12, 2) DEFAULT (1.5), `Data` BLOB DEFAULT (X'00FF'), `Stamp` DATETIME(6) DEFAULT ('2026-01-02 03:04:05.000000'), PRIMARY KEY (`Id`), UNIQUE (`Name`))");
        var dialect = new MySqlDialect();
        await Assert.That(dialect.GetColumnType(ColumnType.Decimal)).IsEqualTo("DECIMAL(65, 30)");
        await Assert.That(dialect.GetColumnType(ColumnType.Guid)).IsEqualTo("CHAR(36)");
        await Assert.That(dialect.FormatLiteral(new TimeOnly(3, 4, 5))).IsEqualTo("'03:04:05.000000'");
        await Assert.That(dialect.FormatLiteral(new DateOnly(2026, 1, 2))).IsEqualTo("'2026-01-02'");
        await Assert.That(dialect.FormatLiteral("\0")).IsEqualTo("CONVERT(X'00' USING utf8mb4)");
        await Assert.That(() => dialect.GetColumnType(ColumnType.Decimal, precision: 66)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => dialect.GetColumnType(ColumnType.Decimal, precision: 40, scale: 31))
            .Throws<ArgumentOutOfRangeException>().WithParameterName("scale");
        await Assert.That(() => dialect.QuoteIdentifier("invalid\0name")).Throws<ArgumentException>();
        await Assert.That(() => dialect.GetColumnType(ColumnType.TimestampWithTimeZone)).Throws<NotSupportedException>();
        await Assert.That(() => dialect.GetColumnType(ColumnType.Interval)).Throws<NotSupportedException>();
        await Assert.That(() => dialect.FormatLiteral(new DateTime(2026, 1, 1).AddTicks(1))).Throws<NotSupportedException>();
        await Assert.That(() => dialect.FormatLiteral(new DateTime(999, 12, 31))).Throws<NotSupportedException>();
        await Assert.That(() => dialect.FormatLiteral(new DateOnly(999, 12, 31))).Throws<NotSupportedException>();
        await Assert.That(() => dialect.FormatLiteral(new TimeOnly(3, 4, 5).Add(TimeSpan.FromTicks(1)))).Throws<NotSupportedException>();
    }

    /// <summary>Checks all three MariaDB RETURNING statements retain parameters and do not enable MySQL RETURNING through shared caches.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <param name="cached">Whether to share cached SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task MariaDbReturningWorksWithoutChangingMySqlCapabilities(bool typed, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new MariaDbDialect(), cache);
        var insert = typed
            ? factory.CreateInsert<PlainRow>().Value(row => row.Name, "Ada").Returning(row => row.Id).Build()
            : factory.CreateInsert().Into("PlainRow").Value("Name", "Ada").Returning("Id").Build();
        var update = typed
            ? factory.CreateUpdate<PlainRow>().Set(row => row.Name, "Changed").Where(row => row.Id, WhereOperator.Equal, 1).Returning(row => row.Id, row => row.Name).Build()
            : factory.CreateUpdate().Table("PlainRow").Set("Name", "Changed").Where("Id", WhereOperator.Equal, 1).Returning("Id", "Name").Build();
        var delete = typed
            ? factory.CreateDelete<PlainRow>().Where(row => row.Id, WhereOperator.Equal, 2).Returning(row => row.Id, row => row.Name).Build()
            : factory.CreateDelete().From("PlainRow").Where("Id", WhereOperator.Equal, 2).Returning("Id", "Name").Build();
        await Assert.That(insert.Sql).IsEqualTo("INSERT INTO `PlainRow` (`Name`) VALUES (@p0) RETURNING `Id`");
        await Assert.That(update.Sql).IsEqualTo("UPDATE `PlainRow` SET `Name` = @p0 WHERE `Id` = @p1 RETURNING `Id`, `Name`");
        await Assert.That(delete.Sql).IsEqualTo("DELETE FROM `PlainRow` WHERE `Id` = @p0 RETURNING `Id`, `Name`");
        await Assert.That(insert.Parameters[0].Value).IsEqualTo("Ada");
        await Assert.That(update.Parameters.Count).IsEqualTo(2);
        await Assert.That(update.Parameters[0].Value).IsEqualTo("Changed");
        await Assert.That(update.Parameters[1].Value).IsEqualTo(1);
        await Assert.That(delete.Parameters[0].Value).IsEqualTo(2);
        var repeated = typed
            ? factory.CreateUpdate<PlainRow>().Set(row => row.Name, "Again").Where(row => row.Id, WhereOperator.Equal, 3).Returning(row => row.Id, row => row.Name).Build()
            : factory.CreateUpdate().Table("PlainRow").Set("Name", "Again").Where("Id", WhereOperator.Equal, 3).Returning("Id", "Name").Build();
        await Assert.That(repeated.Sql).IsEqualTo(update.Sql);
        await Assert.That(repeated.Parameters[0].Value).IsEqualTo("Again");
        await Assert.That(repeated.Parameters[1].Value).IsEqualTo(3);
        if (cached)
        {
            await Assert.That(ReferenceEquals(repeated.Sql, update.Sql)).IsTrue();
        }

        var mysql = new SqlQueryBuilder(new MySqlDialect(), cache);
        await Assert.That(() => mysql.CreateInsert<PlainRow>().Value(row => row.Name, "Ada").Returning(row => row.Id).Build())
            .Throws<NotSupportedException>().WithMessage("The SQL dialect does not support INSERT RETURNING.");
        await Assert.That(() => mysql.CreateUpdate<PlainRow>().Set(row => row.Name, "Changed").Where(row => row.Id, WhereOperator.Equal, 1).Returning(row => row.Id, row => row.Name).Build())
            .Throws<NotSupportedException>().WithMessage("The SQL dialect does not support UPDATE RETURNING.");
        await Assert.That(() => mysql.CreateDelete<PlainRow>().Where(row => row.Id, WhereOperator.Equal, 2).Returning(row => row.Id, row => row.Name).Build())
            .Throws<NotSupportedException>().WithMessage("The SQL dialect does not support DELETE RETURNING.");
    }

    /// <summary>Checks MariaDB schema differences, validation, literal encoding, and cache isolation.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MariaDbSchemaUsesNativeUuidAndExtendedDecimalScale(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var dialect = new MariaDbDialect();
        var factory = new SqlQueryBuilder(dialect, cache);
        var schema = factory.CreateTable().Table("Records")
            .Column("Id", ColumnType.Integer).PrimaryKey("Id").AutoIncrement("Id")
            .Column("Token", ColumnType.Guid).Default("Token", Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"))
            .Column("Amount", ColumnType.Decimal, precision: 65, scale: 38)
            .Column("Name", ColumnType.Text).Default("Name", "O'Brien").Unique("Name")
            .Column("Data", ColumnType.Binary).Unique("Data")
            .Build();
        await Assert.That(schema.Sql).IsEqualTo(
            "CREATE TABLE `Records` (`Id` INTEGER AUTO_INCREMENT NOT NULL, `Token` UUID DEFAULT ('01234567-89ab-cdef-0123-456789abcdef'), `Amount` DECIMAL(65, 38), `Name` TEXT DEFAULT (CONVERT(X'4F27427269656E' USING utf8mb4)), `Data` BLOB, PRIMARY KEY (`Id`), UNIQUE (`Name`), UNIQUE (`Data`))");
        await Assert.That(schema.Parameters.Count).IsEqualTo(0);
        await Assert.That(factory.CreateTable().Table("Tokens").Column("Token", ColumnType.Guid).Build().Sql)
            .IsEqualTo("CREATE TABLE `Tokens` (`Token` UUID)");
        await Assert.That(new SqlQueryBuilder(new MySqlDialect(), cache).CreateTable().Table("Tokens").Column("Token", ColumnType.Guid).Build().Sql)
            .IsEqualTo("CREATE TABLE `Tokens` (`Token` CHAR(36))");
        await Assert.That(() => factory.CreateTable().Table("T").Column("Name", ColumnType.Text).PrimaryKey("Name").Build()).Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateTable().Table("T").Column("Data", ColumnType.Binary).ForeignKey(["Data"], "Parents", "Data").Build()).Throws<NotSupportedException>();
        await Assert.That(() => dialect.GetColumnType(ColumnType.Decimal, precision: 65, scale: 39)).Throws<ArgumentOutOfRangeException>().WithParameterName("scale");
        await Assert.That(() => dialect.GetColumnType(ColumnType.Decimal, precision: 66)).Throws<ArgumentOutOfRangeException>().WithParameterName("precision");
        await Assert.That(() => dialect.GetColumnType(ColumnType.Guid, length: 36)).Throws<ArgumentException>();
        await Assert.That(() => dialect.GetColumnType(ColumnType.TimestampWithTimeZone)).Throws<NotSupportedException>();
        await Assert.That(() => dialect.GetColumnType(ColumnType.Interval)).Throws<NotSupportedException>();
        await Assert.That(() => dialect.QuoteIdentifier("bad\0name")).Throws<ArgumentException>().WithParameterName("identifier");
        await Assert.That(() => dialect.GetParameterName(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => dialect.FormatLiteral(new DateTime(2026, 1, 1).AddTicks(1))).Throws<NotSupportedException>();
        await Assert.That(dialect.FormatLiteral(new DateOnly(2026, 1, 2))).IsEqualTo("'2026-01-02'");
        await Assert.That(dialect.FormatLiteral(new TimeOnly(3, 4, 5))).IsEqualTo("'03:04:05.000000'");
    }

    /// <summary>Checks MariaDB supports restricted projections with valid signed casts and rejects FULL JOIN atomically.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MariaDbRestrictedProjectionsUseSignedCasts()
    {
        var factory = new SqlQueryBuilder(new MariaDbDialect());
        var cast = factory.CreateSelect<PlainRow>().Select(row => Math.Abs((long)row.Id), "Magnitude").Build();
        await Assert.That(cast.Sql).IsEqualTo("SELECT ABS(CAST(`Id` AS SIGNED)) AS `Magnitude` FROM `PlainRow`");
        var modulo = factory.CreateSelect<PlainRow>().Select(row => row.Id % 3, "Remainder").Build();
        await Assert.That(modulo.Sql).IsEqualTo("SELECT (`Id` % @p0) AS `Remainder` FROM `PlainRow`");
        await Assert.That(modulo.Parameters[0].Value).IsEqualTo(3);
        var joined = factory.CreateSelect<PlainRow>().Select([row => row.Id]);
        await Assert.That(() => joined.Join<UserRow>(JoinType.Full, (row, user) => row.Id == user.Id)).Throws<NotSupportedException>();
        await Assert.That(joined.Join<UserRow>(JoinType.Left, (row, user) => row.Id == user.Id).Build().Sql.Contains("LEFT JOIN")).IsTrue();
    }

    /// <summary>Gets or sets the InvalidParameterIndexReportsItsName value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidParameterIndexReportsItsName()
    {
        await Assert.That(() => new SqliteDialect().GetParameterName(-1))
            .Throws<ArgumentOutOfRangeException>().WithParameterName("index");
    }

    /// <summary>Gets or sets the BuiltInDialectsSupportInsertReturning value.</summary>
    /// <param name="postgres">The postgres value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BuiltInDialectsSupportInsertReturning(bool postgres)
    {
        ISqlDialect dialect = postgres ? new PostgreSqlDialect() : new SqliteDialect();
        var factory = new SqlQueryBuilder(dialect);
        var query = factory.CreateInsert<UserRow>().Value(user => user.Name, "Ada")
            .Returning(user => user.Id, user => user.Name).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "INSERT INTO \"Users\" (\"Name\") VALUES (@p0) RETURNING \"Id\", \"Name\"");
    }

    /// <summary>Gets or sets the CustomDialectWithoutReturningCapabilityRejectsReturning value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectWithoutReturningCapabilityRejectsReturning()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
        var insert = factory.CreateInsert().Into("Users").Value("Name", "Ada").Returning("Id");
        await Assert.That(() => insert.Build()).Throws<NotSupportedException>();
    }

    /// <summary>Checks unsupported custom ALTER TABLE cannot reuse SQL from a built-in dialect.</summary>
    /// <param name="cached">Whether factories share a SQL cache.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CustomDialectRejectsAlterTableWithAndWithoutCache(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var builtin = new SqlQueryBuilder(new SqliteDialect(), cache);
        builtin.CreateAlterTable().Table("Users").AddColumn("Name", ColumnType.Text).Build();
        builtin.CreateAlterTable().Table("Users").RenameTable("People").Build();
        var custom = new SqlQueryBuilder(new CustomDialect(), cache).CreateAlterTable().Table("Users");
        await Assert.That(() => custom.AddColumn("Name", ColumnType.Text).Build()).Throws<NotSupportedException>();
        await Assert.That(() => custom.RenameTable("People").Build()).Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the CustomDialectRetainsArithmeticButRejectsRestrictedProjectionForms value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectRetainsArithmeticButRejectsRestrictedProjectionForms()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
        var query = factory.CreateSelect<UserRow>().Select(user => user.Id + 1, "Next").Build();
        await Assert.That(query.Sql).IsEqualTo("SELECT ([Id] + :value00) AS [Next] FROM [Users]");
        await Assert.That(() => factory.CreateSelect<UserRow>().Select(user => user.Id % 3, "Value").Build())
            .Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateSelect<UserRow>().Select(user => -(long)user.Id, "Value").Build())
            .Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the CustomDialectControlsEveryExistingBuilder value.</summary>
    /// <returns>The operation result.</returns>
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
            "DELETE FROM [Users] WHERE [Name] = :value00",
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

    /// <summary>Gets or sets the CustomDialectFlowsThroughJoinsGroupsNestedExistsAndPreviews value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectFlowsThroughJoinsGroupsNestedExistsAndPreviews()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
        var query = factory.CreateSelect<UserRow>().Select([user => user.Name]).Select(AggregateFunction.Count, alias: "Total")
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(group => group.Where(user => user.Id, WhereOperator.In, Enumerable.Range(1, 11).ToArray())
                .AndWhere(user => user.Name, WhereOperator.IsNotNull))
            .WhereExists<DepartmentRow>(
                subquery => subquery
                    .Where(department => department.Name, WhereOperator.Equal, "Engineering")
                    .WhereExists<UserRow>(
                        inner => inner.Where(user => user.Name, WhereOperator.Equal, "Ada"),
                        (department, user) => department.Id == user.DepartmentId),
                (user, department) => user.DepartmentId == department.Id)
            .GroupBy(user => user.Name).Having(AggregateFunction.Count, WhereOperator.GreaterThan, 0).OrderBy(user => user.Name)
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
        await Assert.That(query.ToString(formatted: false, inlineParameters: true)!.Contains(":value")).IsFalse();
        await Assert.That(query.ToString(formatted: false, inlineParameters: true)!.Contains("'Engineering'")).IsTrue();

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

        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(reader.GetInt32(1)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the CustomDialectSharesWriteParametersWithCorrelatedSubqueries value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectSharesWriteParametersWithCorrelatedSubqueries()
    {
        var factory = new SqlQueryBuilder(new CustomDialect());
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
        await Assert.That(query.ToString(formatted: false, inlineParameters: true)!.Contains(":value")).IsFalse();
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

    /// <summary>Gets or sets the CustomDialectControlsSchemaTypesDefaultsKeysAndConstraintIdentifiers value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectControlsSchemaTypesDefaultsKeysAndConstraintIdentifiers()
    {
        var dialect = new CustomDialect();
        var factory = new SqlQueryBuilder(dialect);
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
            .Column(user => user.Id, ColumnType.Integer, nullable: false)
            .Column(user => user.DepartmentId, ColumnType.Integer, nullable: false)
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

    /// <summary>Gets or sets the BothDialectsPreserveSqlAndParametersAcrossAllExistingBuilders value.</summary>
    /// <param name="postgres">The postgres value.</param>
    /// <returns>The operation result.</returns>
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
            "DELETE FROM \"Users\" WHERE \"Name\" = @p0",
        ];
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(queries[index].Sql).IsEqualTo(expected[index]);
            await Assert.That(queries[index].Parameters.Count).IsEqualTo(1);
            await Assert.That(queries[index].Parameters[0].Name).IsEqualTo("@p0");
            await Assert.That(queries[index].Parameters[0].Value).IsEqualTo("Ada");
        }
    }

    /// <summary>Checks that a dialect is required even when caches are omitted.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task FactoryRequiresDialect()
    {
        await Assert.That(() => new SqlQueryBuilder(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Gets or sets the BuildQueries value.</summary>
    /// <param name="dialect">The dialect value.</param>
    /// <returns>The operation result.</returns>
    private static IBuiltQuery[] BuildQueries(ISqlDialect dialect)
    {
        var factory = new SqlQueryBuilder(dialect);
        return
        [
            factory.CreateSelect<UserRow>().Select([user => user.Id])
                .WhereExists<DepartmentRow>(subquery => subquery.Where(row => row.Name, WhereOperator.Equal, "Ada"))
                .Build(),
            factory.CreateSelect().From("Users").Select("Id")
                .WhereExists(subquery => subquery.From("Departments").Where("label", WhereOperator.Equal, "Ada"))
                .Build(),
            factory.CreateInsert<UserRow>().Columns(user => user.Name).Values([new UserRow { Name = "Ada" }]).Build(),
            factory.CreateInsert().Into("Users").Columns("Name").Values("Ada").Build(),
            factory.CreateUpdate<UserRow>().Set(user => user.Name, "Ada").AllowAllRows().Build(),
            factory.CreateUpdate().Table("Users").Set("Name", "Ada").AllowAllRows().Build(),
            factory.CreateDelete<UserRow>().Where(user => user.Name, WhereOperator.Equal, "Ada").Build(),
            factory.CreateDelete().From("Users").Where("Name", WhereOperator.Equal, "Ada").Build(),
        ];
    }

    /// <summary>Gets or sets the CustomDialect value.</summary>
    private class CustomDialect : IArithmeticProjectionDialect
    {
        private readonly SqliteDialect sqlite = new();

        /// <summary>Gets the AutoIncrementClause value.</summary>
        public string AutoIncrementClause => "PRIMARY KEY";

        /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
        public bool AutoIncrementIncludesPrimaryKey => true;

        /// <inheritdoc />
        public bool SupportsDateTimeOffsetArithmetic => false;

        /// <inheritdoc />
        public bool SupportsArithmeticBinaryOperator(string operatorText)
        {
            return operatorText is "+";
        }

        /// <inheritdoc />
        public bool SupportsArithmeticUnaryOperator(string operatorText)
        {
            return false;
        }

        /// <summary>Gets or sets the QuoteIdentifier value.</summary>
        /// <param name="identifier">The identifier value.</param>
        /// <returns>The operation result.</returns>
        public string QuoteIdentifier(string identifier)
        {
            return $"[{identifier.Replace("]", "]]")}]";
        }

        /// <summary>Gets or sets the GetParameterName value.</summary>
        /// <param name="index">The index value.</param>
        /// <returns>The operation result.</returns>
        public string GetParameterName(int index)
        {
            return ":value" + index.ToString("D2", CultureInfo.InvariantCulture);
        }

        /// <summary>Gets or sets the GetColumnType value.</summary>
        /// <param name="type">The type value.</param>
        /// <param name="length">The length value.</param>
        /// <param name="precision">The precision value.</param>
        /// <param name="scale">The scale value.</param>
        /// <returns>The operation result.</returns>
        public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
        {
            return type switch
            {
                ColumnType.Text => $"VARCHAR({(length ?? 255).ToString(CultureInfo.InvariantCulture)})",
                ColumnType.Boolean => "CUSTOM_INTEGER",
                _ => this.sqlite.GetColumnType(type, length, precision, scale),
            };
        }

        /// <summary>Gets or sets the FormatLiteral value.</summary>
        /// <param name="value">The value value.</param>
        /// <returns>The operation result.</returns>
        public string FormatLiteral(object? value)
        {
            return value is bool boolean
                ? (boolean ? "TRUE" : "FALSE")
                : this.sqlite.FormatLiteral(value);
        }

        /// <inheritdoc />
        public string GetArithmeticCastType(ColumnType type)
        {
            return this.sqlite.GetArithmeticCastType(type);
        }

        /// <inheritdoc />
        public void AppendArithmeticFunction(StringBuilder sql, string function, IReadOnlyList<Action> appendArguments)
        {
            if (function != "STR_UPPER")
            {
                throw new NotSupportedException($"The SQL dialect does not support {function} projections.");
            }

            sql.Append("CUSTOM_UPPER(");
            appendArguments[0]();
            sql.Append(')');
        }
    }

    private sealed class CapableCustomDialect : CustomDialect, IDialectCapabilities
    {
        /// <inheritdoc />
        public string CacheKey => "capable-custom";

        /// <inheritdoc />
        public InsertConflictSyntax InsertConflictSyntax => InsertConflictSyntax.OnDuplicateKey;

        /// <inheritdoc />
        public bool UpsertUsesValuesReference => true;
    }
}
