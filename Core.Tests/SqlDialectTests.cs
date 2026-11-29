// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using System.Globalization;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

/// <summary>Gets or sets the SqlDialectTests value.</summary>
public sealed class SqlDialectTests
{
    /// <summary>Checks PostgreSQL renders write RETURNING with both public APIs.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PostgreSqlSupportsUpdateAndDeleteReturning(bool typed)
    {
        var factory = new SelectQueryBuilder(new PostgreSqlDialect(), new LruQueryCache());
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
        var factory = new SelectQueryBuilder(dialect, new LruQueryCache());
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
        var factory = new SelectQueryBuilder(new MySqlDialect(), new LruQueryCache());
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
    public async Task MySqlSupportsJoinedAndProjectedQueries()
    {
        var factory = new SelectQueryBuilder(new MySqlDialect(), new LruQueryCache());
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
        var factory = new SelectQueryBuilder(new MySqlDialect(), new LruQueryCache());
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
        IQueryCache cache = cached ? new LruQueryCache(100) : new NoCacheQueryCache();
        var factory = new SelectQueryBuilder(new MariaDbDialect(), cache);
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

        var mysql = new SelectQueryBuilder(new MySqlDialect(), cache);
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
        IQueryCache cache = cached ? new LruQueryCache(100) : new NoCacheQueryCache();
        var dialect = new MariaDbDialect();
        var factory = new SelectQueryBuilder(dialect, cache);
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
        await Assert.That(new SelectQueryBuilder(new MySqlDialect(), cache).CreateTable().Table("Tokens").Column("Token", ColumnType.Guid).Build().Sql)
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
        var factory = new SelectQueryBuilder(new MariaDbDialect(), new LruQueryCache());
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
        var factory = new SelectQueryBuilder(dialect, new LruQueryCache());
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
        var factory = new SelectQueryBuilder(new CustomDialect(), new LruQueryCache());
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
        IQueryCache cache = cached ? new LruQueryCache() : new NoCacheQueryCache();
        var builtin = new SelectQueryBuilder(new SqliteDialect(), cache);
        builtin.CreateAlterTable().Table("Users").AddColumn("Name", ColumnType.Text).Build();
        builtin.CreateAlterTable().Table("Users").RenameTable("People").Build();
        var custom = new SelectQueryBuilder(new CustomDialect(), cache).CreateAlterTable().Table("Users");
        await Assert.That(() => custom.AddColumn("Name", ColumnType.Text).Build()).Throws<NotSupportedException>();
        await Assert.That(() => custom.RenameTable("People").Build()).Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the CustomDialectRetainsArithmeticButRejectsRestrictedProjectionForms value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectRetainsArithmeticButRejectsRestrictedProjectionForms()
    {
        var factory = new SelectQueryBuilder(new CustomDialect(), new LruQueryCache());
        var query = factory.CreateSelect<UserRow>().Select(user => user.Id + 1, "Next").Build();
        await Assert.That(query.Sql).IsEqualTo("SELECT ([Id] + :value00) AS [Next] FROM [Users]");
        await Assert.That(() => factory.CreateSelect<UserRow>().Select(user => user.Id % 3, "Value"))
            .Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateSelect<UserRow>().Select(user => -(long)user.Id, "Value"))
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
        var factory = new SelectQueryBuilder(new CustomDialect(), new LruQueryCache());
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
        var factory = new SelectQueryBuilder(new CustomDialect(), new LruQueryCache());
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

    /// <summary>Gets or sets the CustomDialectControlsSchemaTypesDefaultsKeysAndConstraintIdentifiers value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CustomDialectControlsSchemaTypesDefaultsKeysAndConstraintIdentifiers()
    {
        var dialect = new CustomDialect();
        var factory = new SelectQueryBuilder(dialect, new LruQueryCache());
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

    /// <summary>Gets or sets the FactoryRequiresDialectAndCache value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task FactoryRequiresDialectAndCache()
    {
        await Assert.That(() => new SelectQueryBuilder(null!, new LruQueryCache())).Throws<ArgumentNullException>();
        await Assert.That(() => new SelectQueryBuilder(new SqliteDialect(), null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Gets or sets the BuildQueries value.</summary>
    /// <param name="dialect">The dialect value.</param>
    /// <returns>The operation result.</returns>
    private static IBuiltQuery[] BuildQueries(ISqlDialect dialect)
    {
        var factory = new SelectQueryBuilder(dialect, new LruQueryCache());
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
    private sealed class CustomDialect : ISqlDialect
    {
        private readonly SqliteDialect sqlite = new();

        /// <summary>Gets the AutoIncrementClause value.</summary>
        public string AutoIncrementClause => "PRIMARY KEY";

        /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
        public bool AutoIncrementIncludesPrimaryKey => true;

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
    }
}
