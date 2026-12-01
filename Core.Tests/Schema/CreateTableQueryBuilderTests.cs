// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Schema;

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

/// <summary>Gets or sets the CreateTableQueryBuilderTests value.</summary>
public sealed class CreateTableQueryBuilderTests
{
    private static readonly SqlQueryBuilder Queries =
        new(new SqliteDialect());

    /// <summary>Checks targets, keys, generated columns, and defaults reject replacement without mutation.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SingleUseTableSettingsRejectReplacement()
    {
        var initial = Queries.CreateTable();
        var table = initial.Table("Rows").Column("Id", ColumnType.Integer).Column("Other", ColumnType.Integer)
            .PrimaryKey("Id").AutoIncrement("Id").Default("Other", null);
        var original = table.Build().Sql;
        await Assert.That(() => initial.Table("Changed")).Throws<InvalidOperationException>();
        await Assert.That(() => table.PrimaryKey("Other")).Throws<InvalidOperationException>();
        await Assert.That(() => table.AutoIncrement("Id")).Throws<InvalidOperationException>();
        await Assert.That(() => table.Default("Other", 1)).Throws<InvalidOperationException>();
        await Assert.That(table.Build().Sql).IsEqualTo(original);

        var typed = Queries.CreateTable<ChildRow>()
            .Column(row => row.Id, ColumnType.Integer).Column(row => row.ParentId, ColumnType.Integer)
            .PrimaryKey(row => row.Id).AutoIncrement(row => row.Id).Default(row => row.ParentId, (int?)null);
        var typedOriginal = typed.Build().Sql;
        await Assert.That(() => typed.PrimaryKey(row => row.ParentId)).Throws<InvalidOperationException>();
        await Assert.That(() => typed.AutoIncrement(row => row.Id)).Throws<InvalidOperationException>();
        await Assert.That(() => typed.Default(row => row.ParentId, (int?)1)).Throws<InvalidOperationException>();
        await Assert.That(typed.Build().Sql).IsEqualTo(typedOriginal);
    }

    /// <summary>Checks that table definitions do not infer columns or model attributes.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task TypedTableRequiresExplicitColumnsAndConstraints()
    {
        await Assert.That(() => Queries.CreateTable<InferredRow>().Build()).Throws<InvalidOperationException>();
        var builder = Queries.CreateTable<InferredRow>().Column(row => row.Id, ColumnType.Integer);
        await Assert.That(builder.Build().Sql).IsEqualTo("CREATE TABLE \"mapped\"\"schema\" (\"Id\" INTEGER)");
        await Assert.That(Queries.CreateTable<InferredRow>().Column(row => row.Name, ColumnType.Text).Build().Sql)
            .IsEqualTo("CREATE TABLE \"mapped\"\"schema\" (\"display\"\"name\" TEXT)");
        await Assert.That(() => builder.Column(row => row.Id, ColumnType.Integer)).Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateTable<InferredRow>().PrimaryKey(row => row.Id).Build()).Throws<InvalidOperationException>();
        await Assert.That(Queries.CreateTable<ParentRow>("custom.table").Column(row => row.Id, ColumnType.Integer).Build().Sql)
            .IsEqualTo("CREATE TABLE \"custom.table\" (\"Id\" INTEGER)");
        await Assert.That(Queries.CreateTable<RuntimeScalarRow>().Column(row => row.Day, ColumnType.Date).Build().Sql)
            .IsEqualTo("CREATE TABLE \"RuntimeScalarRow\" (\"Day\" TEXT)");
        await Assert.That(() => Queries.CreateTable<ParentRow>(" ")).Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateTable<ParentRow>(schema: " ")).Throws<ArgumentException>();
        await Assert.That(Queries.CreateTable<UnsupportedRow>().Column(row => row.Value, ColumnType.Text).Build().Sql)
            .IsEqualTo("CREATE TABLE \"UnsupportedRow\" (\"Value\" TEXT)");
    }

    /// <summary>Gets or sets the MultipleGeneratedKeysAndDuplicateConstraintNamesAreRejected value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MultipleGeneratedKeysAndDuplicateConstraintNamesAreRejected()
    {
        var schema = Queries.CreateTable().Table("T").Column("Id", ColumnType.Integer)
            .Column("Other", ColumnType.Integer).PrimaryKey("Id").AutoIncrement("Id");
        await Assert.That(() => schema.AutoIncrement("Other")).Throws<InvalidOperationException>();
        await Assert.That(() => schema.Unique("Id", "id")).Throws<ArgumentException>();
        await Assert.That(() => schema.Unique()).Throws<ArgumentException>();
        await Assert.That(schema.Build().Sql).IsEqualTo(
            "CREATE TABLE \"T\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, \"Other\" INTEGER)");
    }

    /// <summary>Gets or sets the IntegerDefaultsRespectTypeBoundsAndFailedChangesAreAtomic value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task IntegerDefaultsRespectTypeBoundsAndFailedChangesAreAtomic()
    {
        var schema = Queries.CreateTable().Table("T")
            .Column("Small", ColumnType.SmallInt).Default("Small", short.MaxValue)
            .Column("Large", ColumnType.BigInt).Default("Large", long.MinValue);
        await Assert.That(() => schema.Default("Small", (int)short.MaxValue + 1)).Throws<ArgumentException>();
        await Assert.That(() => schema.Default("Large", ulong.MaxValue)).Throws<ArgumentException>();
        await Assert.That(schema.Build().Sql).IsEqualTo(
            "CREATE TABLE \"T\" (\"Small\" INTEGER DEFAULT (32767), \"Large\" INTEGER DEFAULT (-9223372036854775808))");
    }

    /// <summary>Gets or sets the FactoriesRenderTheirConfiguredDialectAndFormatNumbersInvariantly value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task FactoriesRenderTheirConfiguredDialectAndFormatNumbersInvariantly()
    {
        static ICreateTableReadyQueryBuilder Configure(SqlQueryBuilder factory)
        {
            return factory.CreateTable().Table("Rows")
                .Column("Amount", ColumnType.Decimal, precision: 8, scale: 2).Default("Amount", 12.50m)
                .Column("Name", ColumnType.Text, length: 20).Default("Name", "A\\B");
        }

        var postgresBuilder = Configure(new SqlQueryBuilder(new PostgreSqlDialect()));
        var sqliteBuilder = Configure(Queries);
        var culture = CultureInfo.CurrentCulture;
        IBuiltQuery sqlite;
        IBuiltQuery postgres;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            postgres = postgresBuilder.Build();
            sqlite = sqliteBuilder.Build();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        await Assert.That(postgres.Sql).IsEqualTo(
            "CREATE TABLE \"Rows\" (\"Amount\" NUMERIC(8, 2) DEFAULT (12.50), \"Name\" VARCHAR(20) DEFAULT (E'A\\\\B'))");
        await Assert.That(sqlite.Sql).IsEqualTo(
            "CREATE TABLE \"Rows\" (\"Amount\" NUMERIC(8, 2) DEFAULT (12.50), \"Name\" TEXT DEFAULT ('A\\B'))");
        await Assert.That(postgresBuilder.Build().Sql).IsEqualTo(postgres.Sql);
        await using var connection = OpenDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = sqlite.Sql + "; INSERT INTO Rows DEFAULT VALUES; SELECT Amount FROM Rows";
        await Assert.That(Convert.ToDecimal(command.ExecuteScalar(), CultureInfo.InvariantCulture)).IsEqualTo(12.50m);
    }

    /// <summary>Gets or sets the SqliteGeneratedKeysDefaultsAndConstraintsExecute value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SqliteGeneratedKeysDefaultsAndConstraintsExecute()
    {
        var bytes = new byte[] { 0, 255 };
        var builder = Queries.CreateTable().Table("people\"rows").IfNotExists()
            .Column("Id", ColumnType.BigInt)
            .Column("Name", ColumnType.Text, nullable: false, length: 40)
            .Column("Active", ColumnType.Boolean, nullable: false)
            .Column("Data", ColumnType.Binary)
            .Column("ParentId", ColumnType.Integer)
            .PrimaryKey("Id").AutoIncrement("Id").Unique("Name")
            .Default("Name", "O'Brien @p0; DROP TABLE Parents; --")
            .Default("Active", true).Default("Data", bytes)
            .ForeignKey(["ParentId"], "Parents", "Id");
        bytes[0] = 42;
        var query = builder.Build();
        await Assert.That(query.Sql).IsEqualTo(
            "CREATE TABLE IF NOT EXISTS \"people\"\"rows\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, \"Name\" TEXT NOT NULL DEFAULT ('O''Brien @p0; DROP TABLE Parents; --'), \"Active\" INTEGER NOT NULL DEFAULT (1), \"Data\" BLOB DEFAULT (X'00FF'), \"ParentId\" INTEGER, UNIQUE (\"Name\"), FOREIGN KEY (\"ParentId\") REFERENCES \"Parents\" (\"Id\"))");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
        await Assert.That(query.ToString(formatted: true)).IsEqualTo(
            """
            CREATE TABLE IF NOT EXISTS "people""rows" (
                "Id" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL,
                "Name" TEXT NOT NULL DEFAULT ('O''Brien @p0; DROP TABLE Parents; --'),
                "Active" INTEGER NOT NULL DEFAULT (1),
                "Data" BLOB DEFAULT (X'00FF'),
                "ParentId" INTEGER,
                UNIQUE ("Name"),
                FOREIGN KEY ("ParentId") REFERENCES "Parents" ("Id")
            )
            """.ReplaceLineEndings(Environment.NewLine));

        await using var connection = OpenDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Parents (Id INTEGER PRIMARY KEY); INSERT INTO Parents VALUES (1)";
        command.ExecuteNonQuery();
        command.CommandText = query.Sql;
        command.ExecuteNonQuery();
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO \"people\"\"rows\" (ParentId) VALUES (1)";
        command.ExecuteNonQuery();
        command.CommandText = "SELECT Id, Name, Active, hex(Data) FROM \"people\"\"rows\"";
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt64(0)).IsEqualTo(1);
            await Assert.That(reader.GetString(1)).IsEqualTo("O'Brien @p0; DROP TABLE Parents; --");
            await Assert.That(reader.GetInt32(2)).IsEqualTo(1);
            await Assert.That(reader.GetString(3)).IsEqualTo("00FF");
        }

        command.CommandText = "INSERT INTO \"people\"\"rows\" (ParentId) VALUES (1)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "INSERT INTO \"people\"\"rows\" (Name) VALUES (NULL)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "INSERT INTO \"people\"\"rows\" (Name, ParentId) VALUES ('Other', 2)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "DELETE FROM \"people\"\"rows\"; INSERT INTO \"people\"\"rows\" (Name) VALUES ('New'); SELECT Id FROM \"people\"\"rows\"";
        await Assert.That(Convert.ToInt64(command.ExecuteScalar())).IsEqualTo(2);
        builder.Column("Later", ColumnType.Text);
        await Assert.That(query.Sql.Contains("Later")).IsFalse();
    }

    /// <summary>Gets or sets the CompositeKeysAndUniqueForeignKeysExecuteAndSnapshotColumnLists value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CompositeKeysAndUniqueForeignKeysExecuteAndSnapshotColumnLists()
    {
        var parent = Queries.CreateTable().Table("Parents")
            .Column("A", ColumnType.Integer).Column("B", ColumnType.Integer).PrimaryKey("A", "B")
            .Build();
        string[] columns = ["ParentA", "ParentB"];
        string[] references = ["A", "B"];
        var builder = Queries.CreateTable().Table("Children")
            .Column("Id", ColumnType.Integer).Column("Part", ColumnType.Integer)
            .Column("ParentA", ColumnType.Integer).Column("ParentB", ColumnType.Integer)
            .PrimaryKey("Id", "Part").Unique(columns).ForeignKey(columns, "Parents", references);
        columns[0] = "Changed";
        references[0] = "Changed";
        var query = builder.Build();
        await using var connection = OpenDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = parent.Sql + "; " + query.Sql + "; INSERT INTO Parents VALUES (1, 2); INSERT INTO Children VALUES (1, 1, 1, 2)";
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO Children VALUES (1, 1, NULL, NULL)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "INSERT INTO Children VALUES (2, 1, 1, 2)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "INSERT INTO Children VALUES (2, 1, 1, 3)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "INSERT INTO Children VALUES (NULL, 1, NULL, NULL)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
    }

    /// <summary>Gets or sets the PostgreSqlRendersPortableTypesIdentityAndLiteralDefaults value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task PostgreSqlRendersPortableTypesIdentityAndLiteralDefaults()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = factory.CreateTable().Table("Types").IfNotExists()
            .Column("Id", ColumnType.BigInt).PrimaryKey("Id").AutoIncrement("Id")
            .Column("Small", ColumnType.SmallInt).Column("Int", ColumnType.Integer)
            .Column("Single", ColumnType.Real).Column("Double", ColumnType.Double)
            .Column("Amount", ColumnType.Decimal, precision: 12, scale: 2).Default("Amount", 12.50m)
            .Column("Flag", ColumnType.Boolean).Default("Flag", true)
            .Column("Name", ColumnType.Text, length: 40).Default("Name", "O'Brien\\files")
            .Column("Data", ColumnType.Binary).Default("Data", new byte[] { 0, 255 })
            .Column("Key", ColumnType.Guid).Default("Key", Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"))
            .Column("Day", ColumnType.Date).Default("Day", new DateOnly(2026, 1, 2))
            .Column("Time", ColumnType.Time).Default("Time", new TimeOnly(3, 4, 5))
            .Column("Stamp", ColumnType.Timestamp).Default("Stamp", new DateTime(2026, 1, 2, 3, 4, 5))
            .Column("Zone", ColumnType.TimestampWithTimeZone)
                .Default("Zone", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5)))
            .Column("Span", ColumnType.Interval).Default("Span", TimeSpan.FromDays(1))
            .Unique("Name", "Key").ForeignKey(["Int", "Small"], "Parents", "A", "B")
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "CREATE TABLE IF NOT EXISTS \"Types\" (\"Id\" BIGINT GENERATED BY DEFAULT AS IDENTITY NOT NULL, \"Small\" SMALLINT, \"Int\" INTEGER, \"Single\" REAL, \"Double\" DOUBLE PRECISION, \"Amount\" NUMERIC(12, 2) DEFAULT (12.50), \"Flag\" BOOLEAN DEFAULT (TRUE), \"Name\" VARCHAR(40) DEFAULT (E'O''Brien\\\\files'), \"Data\" BYTEA DEFAULT (decode('00FF', 'hex')), \"Key\" UUID DEFAULT ('01234567-89ab-cdef-0123-456789abcdef'), \"Day\" DATE DEFAULT ('2026-01-02'), \"Time\" TIME DEFAULT ('03:04:05.0000000'), \"Stamp\" TIMESTAMP DEFAULT ('2026-01-02T03:04:05.0000000'), \"Zone\" TIMESTAMP WITH TIME ZONE DEFAULT ('2026-01-02T03:04:05.0000000-05:00'), \"Span\" INTERVAL DEFAULT ('86400 seconds'), PRIMARY KEY (\"Id\"), UNIQUE (\"Name\", \"Key\"), FOREIGN KEY (\"Int\", \"Small\") REFERENCES \"Parents\" (\"A\", \"B\"))");
        await Assert.That(query.Parameters.Count).IsEqualTo(0);
        await Assert.That(query.ToString(formatted: true)).IsEqualTo(
            """
            CREATE TABLE IF NOT EXISTS "Types" (
                "Id" BIGINT GENERATED BY DEFAULT AS IDENTITY NOT NULL,
                "Small" SMALLINT,
                "Int" INTEGER,
                "Single" REAL,
                "Double" DOUBLE PRECISION,
                "Amount" NUMERIC(12, 2) DEFAULT (12.50),
                "Flag" BOOLEAN DEFAULT (TRUE),
                "Name" VARCHAR(40) DEFAULT (E'O''Brien\\files'),
                "Data" BYTEA DEFAULT (decode('00FF', 'hex')),
                "Key" UUID DEFAULT ('01234567-89ab-cdef-0123-456789abcdef'),
                "Day" DATE DEFAULT ('2026-01-02'),
                "Time" TIME DEFAULT ('03:04:05.0000000'),
                "Stamp" TIMESTAMP DEFAULT ('2026-01-02T03:04:05.0000000'),
                "Zone" TIMESTAMP WITH TIME ZONE DEFAULT ('2026-01-02T03:04:05.0000000-05:00'),
                "Span" INTERVAL DEFAULT ('86400 seconds'),
                PRIMARY KEY ("Id"),
                UNIQUE ("Name", "Key"),
                FOREIGN KEY ("Int", "Small") REFERENCES "Parents" ("A", "B")
            )
            """.ReplaceLineEndings(Environment.NewLine));
    }

    /// <summary>Checks explicit definitions with mapped columns and constraints.</summary>
    /// <param name="postgres">The postgres value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExplicitTypedDefinitionsRespectMappingsKeysNullabilityAndDefaults(bool postgres)
    {
        ISqlDialect dialect = postgres ? new PostgreSqlDialect() : new SqliteDialect();
        var factory = new SqlQueryBuilder(dialect);
        var query = factory.CreateTable<InferredRow>().IfNotExists()
            .Column(row => row.Id, ColumnType.Integer)
            .Column(row => row.Name, ColumnType.Text, nullable: false, length: 40).Default(row => row.Name, "O'Brien")
            .Column(row => row.Score, ColumnType.Integer)
            .Column(row => row.Direction, ColumnType.Integer, nullable: false).Default(row => row.Direction, SortDirection.Descending)
            .Column(row => row.Data, ColumnType.Binary)
            .PrimaryKey(row => row.Id).AutoIncrement(row => row.Id).Build();
        var expected = !postgres
            ? "CREATE TABLE IF NOT EXISTS \"mapped\"\"schema\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, \"display\"\"name\" TEXT NOT NULL DEFAULT ('O''Brien'), \"Score\" INTEGER, \"Direction\" INTEGER NOT NULL DEFAULT (1), \"Data\" BLOB)"
            : "CREATE TABLE IF NOT EXISTS \"mapped\"\"schema\" (\"Id\" INTEGER GENERATED BY DEFAULT AS IDENTITY NOT NULL, \"display\"\"name\" VARCHAR(40) NOT NULL DEFAULT ('O''Brien'), \"Score\" INTEGER, \"Direction\" INTEGER NOT NULL DEFAULT (1), \"Data\" BYTEA, PRIMARY KEY (\"Id\"))";
        await Assert.That(query.Sql).IsEqualTo(expected);
        if (!postgres)
        {
            await using var connection = OpenDatabase();
            await using var command = connection.CreateCommand();
            command.CommandText = query.Sql + "; INSERT INTO \"mapped\"\"schema\" DEFAULT VALUES; SELECT \"display\"\"name\" FROM \"mapped\"\"schema\"";
            await Assert.That(command.ExecuteScalar()).IsEqualTo("O'Brien");
        }
    }

    /// <summary>Gets or sets the TypedOverridesCompositeKeysAndForeignKeysExecute value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task TypedOverridesCompositeKeysAndForeignKeysExecute()
    {
        var parent = Queries.CreateTable<ParentRow>().Column(row => row.Id, ColumnType.Integer).PrimaryKey(row => row.Id).Build();
        var query = Queries.CreateTable<ChildRow>()
            .Column(row => row.Id, ColumnType.Integer)
            .Column(row => row.Part, ColumnType.Integer)
            .Column(row => row.ParentId, ColumnType.Integer)
            .Column(row => row.Name, ColumnType.Text, nullable: false, length: 30)
            .Column(row => row.Price, ColumnType.Decimal, precision: 8, scale: 2)
            .Default(row => row.Name, "Ada").Default(row => row.Price, 2.5m)
            .PrimaryKey(row => row.Id, row => row.Part).Unique(row => row.Name)
            .ForeignKey<ParentRow>([row => row.ParentId], row => row.Id).Build();
        await using var connection = OpenDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = parent.Sql + "; " + query.Sql + "; INSERT INTO Parents VALUES (1); INSERT INTO Children (Id, Part, ParentId) VALUES (1, 2, 1); SELECT Name FROM Children";
        await Assert.That(command.ExecuteScalar()).IsEqualTo("Ada");
        command.CommandText = "INSERT INTO Children (Id, Part, ParentId, Name) VALUES (1, 3, 2, 'Other')";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        await Assert.That(() => Queries.CreateTable<ChildRow>().Unique(row => row.Name!.Length))
            .Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateTable<ChildRow>().Column(row => row.Id, ColumnType.Integer)
            .ForeignKey<ParentRow>([row => row.ParentId], row => row.Id).Build()).Throws<ArgumentException>();
    }

    /// <summary>Gets or sets the InvalidSchemasAndFailedChangesAreRejectedWithoutPartialMutation value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidSchemasAndFailedChangesAreRejectedWithoutPartialMutation()
    {
        await Assert.That(() => ((ICreateTableReadyQueryBuilder)Queries.CreateTable()).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => ((ICreateTableReadyQueryBuilder)Queries.CreateTable().Table("Rows")).Build()).Throws<InvalidOperationException>();
        var builder = Queries.CreateTable().Table("Rows").Column("Id", ColumnType.Integer);
        await Assert.That(() => builder.Column("id", ColumnType.Text)).Throws<ArgumentException>();
        await Assert.That(() => builder.Column("Bad", (ColumnType)999)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.Column("Bad", ColumnType.Integer, length: 10)).Throws<ArgumentException>();
        await Assert.That(() => builder.Column("Bad", ColumnType.Decimal, precision: 2, scale: 3)).Throws<ArgumentException>();
        await Assert.That(() => builder.Column("Bad", ColumnType.Decimal, scale: 1)).Throws<ArgumentException>();
        await Assert.That(() => builder.PrimaryKey("Id", "Id")).Throws<ArgumentException>();
        await Assert.That(() => builder.ForeignKey(["Id"], "Parents", "A", "B")).Throws<ArgumentException>();
        await Assert.That(() => builder.Default("Id", "not an integer")).Throws<ArgumentException>();
        await Assert.That(builder.Build().Sql).IsEqualTo("CREATE TABLE \"Rows\" (\"Id\" INTEGER)");
        await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Id", ColumnType.Integer)
            .PrimaryKey("Missing").Build()).Throws<ArgumentException>();
        builder.PrimaryKey("Id");
        await Assert.That(() => builder.Default("Id", null)).Throws<ArgumentException>();
        await Assert.That(() => builder.Default("Id", long.MaxValue)).Throws<ArgumentException>();
        await Assert.That(() => builder.Default("Id", 1).AutoIncrement("Id").Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Id", ColumnType.Text)
            .PrimaryKey("Id").AutoIncrement("Id").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Id", ColumnType.Integer)
            .Column("Part", ColumnType.Integer).PrimaryKey("Id", "Part").AutoIncrement("Id").Build())
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Id", ColumnType.Integer)
            .AutoIncrement("Id").Build()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks explicitly defined modern scalar columns.</summary>
    /// <param name="postgres">The postgres value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ModernScalarsAreRenderedThroughTheStandardLibrary(bool postgres)
    {
        var factory = new SqlQueryBuilder(postgres ? new PostgreSqlDialect() : new SqliteDialect());
        var schema = factory.CreateTable<RuntimeScalarRow>()
            .Column(row => row.Day, ColumnType.Date, nullable: false)
            .Column(row => row.Time, ColumnType.Time, nullable: false)
            .Column(row => row.Factor, ColumnType.Real, nullable: false)
            .Column(row => row.OptionalDay, ColumnType.Date)
            .Default(row => row.Day, new DateOnly(2026, 1, 2))
            .Default(row => row.Time, new TimeOnly(3, 4, 5))
            .Default(row => row.Factor, (Half)0.5f)
            .Default(row => row.OptionalDay, (DateOnly?)null)
            .Build();
        var expected = postgres
            ? "CREATE TABLE \"RuntimeScalarRow\" (\"Day\" DATE NOT NULL DEFAULT ('2026-01-02'), \"Time\" TIME NOT NULL DEFAULT ('03:04:05.0000000'), \"Factor\" REAL NOT NULL DEFAULT (0.5), \"OptionalDay\" DATE DEFAULT (NULL))"
            : "CREATE TABLE \"RuntimeScalarRow\" (\"Day\" TEXT NOT NULL DEFAULT ('2026-01-02'), \"Time\" TEXT NOT NULL DEFAULT ('03:04:05.0000000'), \"Factor\" REAL NOT NULL DEFAULT (0.5), \"OptionalDay\" TEXT DEFAULT (NULL))";
        await Assert.That(schema.Sql).IsEqualTo(expected);
        if (!postgres)
        {
            await using var connection = OpenDatabase();
            await using var command = connection.CreateCommand();
            command.CommandText = schema.Sql + "; INSERT INTO RuntimeScalarRow DEFAULT VALUES; SELECT Day, Time, Factor, OptionalDay FROM RuntimeScalarRow";
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetString(0)).IsEqualTo("2026-01-02");
            await Assert.That(reader.GetString(1)).IsEqualTo("03:04:05.0000000");
            await Assert.That(reader.GetDouble(2)).IsEqualTo(0.5);
            await Assert.That(reader.IsDBNull(3)).IsTrue();
        }
    }

    /// <summary>Checks explicitly defined temporal columns across dialects.</summary>
    /// <param name="postgres">The postgres value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AdditionalScalarTypesAreRenderedForEachDialect(bool postgres)
    {
        var factory = new SqlQueryBuilder(postgres ? new PostgreSqlDialect() : new SqliteDialect());
        var query = factory.CreateTable<AdditionalTemporalRow>()
            .Column(row => row.Enabled, ColumnType.Boolean, nullable: false)
            .Column(row => row.Key, ColumnType.Guid, nullable: false)
            .Column(row => row.Created, ColumnType.Timestamp, nullable: false)
            .Column(row => row.Offset, ColumnType.TimestampWithTimeZone, nullable: false)
            .Column(row => row.Duration, ColumnType.Interval, nullable: false).Build();
        var expected = postgres
            ? "CREATE TABLE \"AdditionalTemporalRow\" (\"Enabled\" BOOLEAN NOT NULL, \"Key\" UUID NOT NULL, \"Created\" TIMESTAMP NOT NULL, \"Offset\" TIMESTAMP WITH TIME ZONE NOT NULL, \"Duration\" INTERVAL NOT NULL)"
            : "CREATE TABLE \"AdditionalTemporalRow\" (\"Enabled\" INTEGER NOT NULL, \"Key\" TEXT NOT NULL, \"Created\" TEXT NOT NULL, \"Offset\" TEXT NOT NULL, \"Duration\" TEXT NOT NULL)";
        await Assert.That(query.Sql).IsEqualTo(expected);
    }

    /// <summary>Checks that unsafe defaults fail explicitly.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task UnsafeDefaultsFailExplicitly()
    {
        var builder = Queries.CreateTable().Table("Rows").Column("Value", ColumnType.Text, length: 3);
        await Assert.That(() => builder.Default("Value", "long")).Throws<ArgumentException>();
        await Assert.That(() => builder.Default("Value", new object())).Throws<ArgumentException>();
        await Assert.That(() => builder.Default("Value", "\0").Build()).Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Value", ColumnType.Double)
            .Default("Value", double.NaN).Build()).Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the OpenDatabase value.</summary>
    /// <returns>The operation result.</returns>
    private static SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON";
        command.ExecuteNonQuery();
        return connection;
    }

    /// <summary>Gets or sets the InferredRow value.</summary>
    [Table("mapped\"schema")]
    private sealed class InferredRow
    {
        /// <summary>Gets the Static value.</summary>
        public static int Static => 0;

        /// <summary>Gets or sets the Id value.</summary>
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        /// <summary>Gets or sets the Name value.</summary>
        [Column("display\"name")]
        [Required]
        [StringLength(40)]
        [DefaultValue("O'Brien")]
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the Score value.</summary>
        public int? Score { get; set; }

        /// <summary>Gets or sets the Direction value.</summary>
        [DefaultValue(SortDirection.Descending)]
        public SortDirection Direction { get; set; }

        /// <summary>Gets or sets the Data value.</summary>
        public byte[]? Data { get; set; }

        /// <summary>Gets or sets the Ignored value.</summary>
        [NotMapped]
        public object? Ignored { get; set; }

        /// <summary>Gets or sets the indexer value.</summary>
        public int this[int index] => index;
    }

    /// <summary>Gets or sets the ParentRow value.</summary>
    [Table("Parents")]
    private sealed class ParentRow
    {
        /// <summary>Gets or sets the Id value.</summary>
        public int Id { get; set; }
    }

    /// <summary>Gets or sets the ChildRow value.</summary>
    [Table("Children")]
    private sealed class ChildRow
    {
        /// <summary>Gets or sets the Id value.</summary>
        public int Id { get; set; }

        /// <summary>Gets or sets the Part value.</summary>
        public int Part { get; set; }

        /// <summary>Gets or sets the ParentId value.</summary>
        public int? ParentId { get; set; }

        /// <summary>Gets or sets the Name value.</summary>
        public string? Name { get; set; }

        /// <summary>Gets or sets the Price value.</summary>
        public decimal Price { get; set; }
    }

    /// <summary>Gets or sets the UnsupportedRow value.</summary>
    private sealed class UnsupportedRow
    {
        /// <summary>Gets or sets the Value value.</summary>
        public object? Value { get; set; }
    }

    /// <summary>Gets or sets the RuntimeScalarRow value.</summary>
    private sealed class RuntimeScalarRow
    {
        /// <summary>Gets or sets the Day value.</summary>
        public DateOnly Day { get; set; }

        /// <summary>Gets or sets the Time value.</summary>
        public TimeOnly Time { get; set; }

        /// <summary>Gets or sets the Factor value.</summary>
        public Half Factor { get; set; }

        /// <summary>Gets or sets the OptionalDay value.</summary>
        public DateOnly? OptionalDay { get; set; }
    }

    /// <summary>Gets or sets the AdditionalTemporalRow value.</summary>
    private sealed class AdditionalTemporalRow
    {
        /// <summary>Gets or sets a value indicating whether gets or sets the Enabled value.</summary>
        public bool Enabled { get; set; }

        /// <summary>Gets or sets the Key value.</summary>
        public Guid Key { get; set; }

        /// <summary>Gets or sets the Created value.</summary>
        public DateTime Created { get; set; }

        /// <summary>Gets or sets the Offset value.</summary>
        public DateTimeOffset Offset { get; set; }

        /// <summary>Gets or sets the Duration value.</summary>
        public TimeSpan Duration { get; set; }
    }
}
