// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

/// <summary>Checks ALTER TABLE syntax, execution, validation, and cached snapshots.</summary>
public sealed class AlterTableQueryBuilderTests
{
    /// <summary>Executes added defaults, renames, and drops without losing existing rows.</summary>
    /// <param name="typed">Whether to resolve mapped selectors.</param>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SqliteSchemaChangesExecuteAndPreserveData(bool typed, bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache, new DictionaryMetadataCache());
        var untyped = factory.CreateAlterTable().Table("people\"rows");
        var mapped = factory.CreateAlterTable<MappedRow>();
        var add = typed
            ? mapped.AddColumn(row => row.Name, ColumnType.Text, nullable: false)
            : untyped.AddColumn("display\"name", ColumnType.Text, nullable: false);
        var defaulted = add.Default("O'Brien @p0; DROP TABLE Users; --").Build();
        await Assert.That(defaulted.Sql).IsEqualTo(
            "ALTER TABLE \"people\"\"rows\" ADD COLUMN \"display\"\"name\" TEXT NOT NULL DEFAULT 'O''Brien @p0; DROP TABLE Users; --'");
        await Assert.That(defaulted.Parameters.Count).IsEqualTo(0);
        await Assert.That(defaulted.ToString(true)).IsEqualTo(
            """
            ALTER TABLE "people""rows"
                ADD COLUMN "display""name" TEXT NOT NULL DEFAULT 'O''Brien @p0; DROP TABLE Users; --'
            """.ReplaceLineEndings(Environment.NewLine));

        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE \"people\"\"rows\" (\"row_id\" INTEGER); INSERT INTO \"people\"\"rows\" VALUES (7)";
        command.ExecuteNonQuery();
        command.CommandText = defaulted.Sql;
        command.ExecuteNonQuery();
        command.CommandText = "SELECT \"display\"\"name\" FROM \"people\"\"rows\"";
        await Assert.That(command.ExecuteScalar()).IsEqualTo("O'Brien @p0; DROP TABLE Users; --");

        command.CommandText = (typed
            ? mapped.RenameColumn(row => row.Name, "renamed\"column")
            : untyped.RenameColumn("display\"name", "renamed\"column")).Build().Sql;
        command.ExecuteNonQuery();
        command.CommandText = (typed
            ? mapped.RenameTable("renamed\"table")
            : untyped.RenameTable("renamed\"table")).Build().Sql;
        command.ExecuteNonQuery();
        command.CommandText = factory.CreateAlterTable().Table("renamed\"table").DropColumn("renamed\"column").Build().Sql;
        command.ExecuteNonQuery();
        command.CommandText = "SELECT row_id FROM \"renamed\"\"table\"";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(7);
        command.CommandText = "SELECT count(*) FROM pragma_table_info('renamed\"table')";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(1);
    }

    /// <summary>Checks both dialects render full column changes and named constraints.</summary>
    /// <param name="mysql">Whether to use MySQL syntax.</param>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task PostgreSqlAndMySqlRenderColumnChangesAndConstraints(bool mysql, bool cached)
    {
        ISqlDialect dialect = mysql ? new MySqlDialect() : new PostgreSqlDialect();
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var table = new SqlQueryBuilder(dialect, cache, new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        var prefix = mysql ? "ALTER TABLE `Rows` " : "ALTER TABLE \"Rows\" ";
        string Quote(string name) => dialect.QuoteIdentifier(name);
        await Assert.That(table.AddColumn("Label", ColumnType.Text, length: 40).Build().Sql)
            .IsEqualTo(prefix + "ADD COLUMN " + Quote("Label") + " VARCHAR(40)");
        await Assert.That(table.ChangeColumn("Amount", ColumnType.Decimal, nullable: false, precision: 8, scale: 2).Default(12.50m).Build().Sql)
            .IsEqualTo(mysql
                ? prefix + "MODIFY COLUMN `Amount` DECIMAL(8, 2) NOT NULL DEFAULT (12.50)"
                : prefix + "ALTER COLUMN \"Amount\" TYPE NUMERIC(8, 2), ALTER COLUMN \"Amount\" SET NOT NULL, ALTER COLUMN \"Amount\" SET DEFAULT (12.50)");
        await Assert.That(table.ChangeColumn("Label", ColumnType.Text, nullable: true, length: 80).Build().Sql)
            .IsEqualTo(mysql
                ? prefix + "MODIFY COLUMN `Label` VARCHAR(80)"
                : prefix + "ALTER COLUMN \"Label\" TYPE VARCHAR(80), ALTER COLUMN \"Label\" DROP NOT NULL");
        await Assert.That(table.DropColumn("Label").Build().Sql).IsEqualTo(prefix + "DROP COLUMN " + Quote("Label"));
        await Assert.That(table.RenameColumn("Label", "Name").Build().Sql)
            .IsEqualTo(prefix + "RENAME COLUMN " + Quote("Label") + " TO " + Quote("Name"));
        await Assert.That(table.RenameTable("Records").Build().Sql).IsEqualTo(prefix + "RENAME TO " + Quote("Records"));
        await Assert.That(table.AddPrimaryKey("pk_rows", "Id", "Part").Build().Sql)
            .IsEqualTo(prefix + "ADD CONSTRAINT " + Quote("pk_rows") + " PRIMARY KEY (" + Quote("Id") + ", " + Quote("Part") + ")");
        await Assert.That(table.AddUnique("uq_rows", "Id", "Part").Build().Sql)
            .IsEqualTo(prefix + "ADD CONSTRAINT " + Quote("uq_rows") + " UNIQUE (" + Quote("Id") + ", " + Quote("Part") + ")");
        await Assert.That(table.AddForeignKey("fk_rows", ["Id", "Part"], "Parents", "A", "B").Build().Sql)
            .IsEqualTo(prefix + "ADD CONSTRAINT " + Quote("fk_rows") + " FOREIGN KEY (" + Quote("Id") + ", " + Quote("Part") +
                ") REFERENCES " + Quote("Parents") + " (" + Quote("A") + ", " + Quote("B") + ")");
        foreach (var kind in Enum.GetValues<TableConstraintType>())
        {
            var removal = kind switch
            {
                TableConstraintType.PrimaryKey => "DROP PRIMARY KEY",
                TableConstraintType.Unique => "DROP INDEX `constraint`",
                TableConstraintType.ForeignKey => "DROP FOREIGN KEY `constraint`",
                TableConstraintType.Check => "DROP CHECK `constraint`",
                _ => throw new InvalidOperationException(),
            };
            if (!mysql)
            {
                removal = "DROP CONSTRAINT " + Quote("constraint");
            }

            await Assert.That(table.DropConstraint("constraint", kind).Build().Sql).IsEqualTo(prefix + removal);
        }
    }

    /// <summary>Checks MariaDB ALTER operations, including its distinct CHECK removal syntax.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MariaDbAlterTableUsesNativeTypesAndConstraintSyntax(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new MariaDbDialect(), cache, new DictionaryMetadataCache());
        var table = factory.CreateAlterTable().Table("Rows");
        await Assert.That(table.AddColumn("Token", ColumnType.Guid).Build().Sql).IsEqualTo("ALTER TABLE `Rows` ADD COLUMN `Token` UUID");
        await Assert.That(table.ChangeColumn("Amount", ColumnType.Decimal, false, precision: 65, scale: 38).Default(1.25m).Build().Sql)
            .IsEqualTo("ALTER TABLE `Rows` MODIFY COLUMN `Amount` DECIMAL(65, 38) NOT NULL DEFAULT (1.25)");
        await Assert.That(table.RenameColumn("Id", "Key").Build().Sql).IsEqualTo("ALTER TABLE `Rows` RENAME COLUMN `Id` TO `Key`");
        await Assert.That(table.RenameTable("Records").Build().Sql).IsEqualTo("ALTER TABLE `Rows` RENAME TO `Records`");
        await Assert.That(table.DropColumn("Old").Build().Sql).IsEqualTo("ALTER TABLE `Rows` DROP COLUMN `Old`");
        await Assert.That(table.AddPrimaryKey("pk", "Id").Build().Sql).IsEqualTo("ALTER TABLE `Rows` ADD CONSTRAINT `pk` PRIMARY KEY (`Id`)");
        await Assert.That(table.AddUnique("uq", "Name").Build().Sql).IsEqualTo("ALTER TABLE `Rows` ADD CONSTRAINT `uq` UNIQUE (`Name`)");
        await Assert.That(table.AddForeignKey("fk", ["Id"], "Parents", "Id").Build().Sql)
            .IsEqualTo("ALTER TABLE `Rows` ADD CONSTRAINT `fk` FOREIGN KEY (`Id`) REFERENCES `Parents` (`Id`)");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.GreaterThan, 0).Build().Sql)
            .IsEqualTo("ALTER TABLE `Rows` ADD CONSTRAINT `ck` CHECK (`Id` > 0)");
        await Assert.That(table.DropConstraint("pk", TableConstraintType.PrimaryKey).Build().Sql).IsEqualTo("ALTER TABLE `Rows` DROP PRIMARY KEY");
        await Assert.That(table.DropConstraint("uq", TableConstraintType.Unique).Build().Sql).IsEqualTo("ALTER TABLE `Rows` DROP INDEX `uq`");
        await Assert.That(table.DropConstraint("fk", TableConstraintType.ForeignKey).Build().Sql).IsEqualTo("ALTER TABLE `Rows` DROP FOREIGN KEY `fk`");
        var removed = table.DropConstraint("ck", TableConstraintType.Check).Build();
        await Assert.That(removed.Sql).IsEqualTo("ALTER TABLE `Rows` DROP CONSTRAINT `ck`");
        await Assert.That(new SqlQueryBuilder(new MySqlDialect(), cache, new DictionaryMetadataCache()).CreateAlterTable().Table("Rows").DropConstraint("ck", TableConstraintType.Check).Build().Sql)
            .IsEqualTo("ALTER TABLE `Rows` DROP CHECK `ck`");
        await Assert.That(() => table.ChangeColumnType("Id", ColumnType.BigInt).Build()).Throws<NotSupportedException>()
            .WithMessage("MariaDB requires ChangeColumn with a complete type and nullability definition.");
        await Assert.That(() => table.SetNullable("Id", true).Build()).Throws<NotSupportedException>();
        await Assert.That(factory.CreateAlterTable<MappedRow>().RenameColumn(row => row.Name, "Name").Build().Sql)
            .IsEqualTo("ALTER TABLE `people\"rows` RENAME COLUMN `display\"name` TO `Name`");
    }

    /// <summary>Checks partial changes preserve unspecified PostgreSQL attributes and require native SQLite support.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PartialChangesUseDialectSpecificCapabilities()
    {
        var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        await Assert.That(postgres.ChangeColumnType("Id", ColumnType.BigInt).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ALTER COLUMN \"Id\" TYPE BIGINT");
        await Assert.That(postgres.SetNullable("Id", false).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ALTER COLUMN \"Id\" SET NOT NULL");
        await Assert.That(postgres.SetNullable("Id", true).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ALTER COLUMN \"Id\" DROP NOT NULL");
        var sqlite = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        await Assert.That(sqlite.SetNullable("Id", false).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ALTER COLUMN \"Id\" SET NOT NULL");
        await Assert.That(sqlite.SetNullable("Id", true).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ALTER COLUMN \"Id\" DROP NOT NULL");
        var mysql = new SqlQueryBuilder(new MySqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        await Assert.That(() => mysql.ChangeColumnType("Id", ColumnType.BigInt).Build()).Throws<NotSupportedException>();
        await Assert.That(() => mysql.SetNullable("Id", false).Build()).Throws<NotSupportedException>();
    }

    /// <summary>Executes native SQLite nullability changes and verifies they enforce existing and new rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SqliteNullabilityChangesExecute()
    {
        var table = new SqlQueryBuilder(new SqliteDialect(), new NoCacheQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Rows (Id INTEGER); INSERT INTO Rows VALUES (NULL)";
        command.ExecuteNonQuery();
        command.CommandText = table.SetNullable("Id", false).Build().Sql;
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = "DELETE FROM Rows; INSERT INTO Rows VALUES (7)";
        command.ExecuteNonQuery();
        command.CommandText = table.SetNullable("Id", false).Build().Sql;
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO Rows VALUES (NULL)";
        await Assert.That(() => command.ExecuteNonQuery()).Throws<SqliteException>();
        command.CommandText = table.SetNullable("Id", true).Build().Sql;
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO Rows VALUES (NULL); SELECT count(*) FROM Rows";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(2);
    }

    /// <summary>Checks SQLite rejects operations that require table rebuilding and invalid added defaults.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SqliteRejectsUnsupportedOperationsAndMissingNotNullDefault()
    {
        var table = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        await Assert.That(() => table.ChangeColumn("Id", ColumnType.BigInt, false).Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.ChangeColumnType("Id", ColumnType.BigInt).Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.AddPrimaryKey("pk", "Id").Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.AddUnique("uq", "Id").Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.AddForeignKey("fk", ["Id"], "Parents", "Id").Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.GreaterThan, 0).Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.DropConstraint("ck", TableConstraintType.Check).Build()).Throws<NotSupportedException>();
        var column = table.AddColumn("Id", ColumnType.Integer, nullable: false);
        await Assert.That(() => column.Build()).Throws<InvalidOperationException>();
        await Assert.That(() => column.Default(DBNull.Value)).Throws<ArgumentException>();
        await Assert.That(column.Default(0).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Id\" INTEGER NOT NULL DEFAULT 0");
        await Assert.That(table.AddColumn("Optional", ColumnType.Integer).Default(DBNull.Value).Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Optional\" INTEGER DEFAULT NULL");
    }

    /// <summary>Checks existing condition validation and dialect literal escaping are reused by CHECK.</summary>
    /// <param name="mysql">Whether to use MySQL literals.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CheckConstraintsUseValidatedLiteralConditions(bool mysql)
    {
        ISqlDialect dialect = mysql ? new MySqlDialect() : new PostgreSqlDialect();
        var table = new SqlQueryBuilder(dialect, new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        var prefix = "ALTER TABLE " + dialect.QuoteIdentifier("Rows") + " ADD CONSTRAINT " + dialect.QuoteIdentifier("ck") + " CHECK (" + dialect.QuoteIdentifier("Id");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.In, new[] { 1, 2 }).Build().Sql)
            .IsEqualTo(prefix + " IN (1, 2))");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.Between, 1, 10).Build().Sql)
            .IsEqualTo(prefix + " BETWEEN 1 AND 10)");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.Equal, DBNull.Value).Build().Sql)
            .IsEqualTo(prefix + " IS NULL)");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.IsNotNull).Build().Sql)
            .IsEqualTo(prefix + " IS NOT NULL)");
        var value = "O'Brien\\files @p0; --";
        var literal = table.AddConstraint("ck", "Id", WhereOperator.Equal, value).Build();
        var expectedLiteral = mysql
            ? "CONVERT(X'4F27427269656E5C66696C6573204070303B202D2D' USING utf8mb4)"
            : "E'O''Brien\\\\files @p0; --'";
        await Assert.That(literal.Sql).IsEqualTo(prefix + " = " + expectedLiteral + ")");
        await Assert.That(literal.Parameters.Count).IsEqualTo(0);
        await Assert.That(literal.ToString(true)).IsEqualTo(
            "ALTER TABLE " + dialect.QuoteIdentifier("Rows") + Environment.NewLine
            + "    ADD CONSTRAINT " + dialect.QuoteIdentifier("ck") + " CHECK (" + dialect.QuoteIdentifier("Id")
            + " = " + expectedLiteral + ")");
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.In, Array.Empty<int>())).Throws<ArgumentException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.In, new object[] { DBNull.Value })).Throws<ArgumentException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.Between, 1)).Throws<ArgumentNullException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.Like, 1)).Throws<ArgumentException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", (WhereOperator)999, 1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks typed ALTER operations resolve mapped columns without inferring new names from CLR properties.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedOperationsResolveMappingsAndRejectUnsupportedSelectors()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
        var table = factory.CreateAlterTable<MappedRow>();
        var prefix = "ALTER TABLE \"people\"\"rows\" ";
        await Assert.That(table.DropColumn(row => row.Id).Build().Sql).IsEqualTo(prefix + "DROP COLUMN \"row_id\"");
        await Assert.That(table.ChangeColumn(row => row.Name, ColumnType.Text, false, length: 80).Build().Sql)
            .IsEqualTo(prefix + "ALTER COLUMN \"display\"\"name\" TYPE VARCHAR(80), ALTER COLUMN \"display\"\"name\" SET NOT NULL");
        await Assert.That(table.ChangeColumnType(row => row.Id, ColumnType.BigInt).Build().Sql)
            .IsEqualTo(prefix + "ALTER COLUMN \"row_id\" TYPE BIGINT");
        await Assert.That(table.SetNullable(row => row.Name, true).Build().Sql)
            .IsEqualTo(prefix + "ALTER COLUMN \"display\"\"name\" DROP NOT NULL");
        await Assert.That(table.AddPrimaryKey("pk", row => row.Id).Build().Sql).IsEqualTo(prefix + "ADD CONSTRAINT \"pk\" PRIMARY KEY (\"row_id\")");
        await Assert.That(table.AddUnique("uq", row => row.Name).Build().Sql).IsEqualTo(prefix + "ADD CONSTRAINT \"uq\" UNIQUE (\"display\"\"name\")");
        await Assert.That(table.AddForeignKey<ParentRow>("fk", [row => row.Id], parent => parent.Id).Build().Sql)
            .IsEqualTo(prefix + "ADD CONSTRAINT \"fk\" FOREIGN KEY (\"row_id\") REFERENCES \"parent\"\"rows\" (\"parent_id\")");
        await Assert.That(table.AddConstraint("ck", row => row.Id, WhereOperator.GreaterThan, 0).Build().Sql)
            .IsEqualTo(prefix + "ADD CONSTRAINT \"ck\" CHECK (\"row_id\" > 0)");
        await Assert.That(table.DropConstraint("ck", TableConstraintType.Check).Build().Sql).IsEqualTo(prefix + "DROP CONSTRAINT \"ck\"");
        await Assert.That(() => table.DropColumn(row => row.Ignored)).Throws<ArgumentException>();
        await Assert.That(() => table.AddUnique("uq", row => row.Name, row => row.Ignored)).Throws<ArgumentException>();
        await Assert.That(() => table.AddForeignKey<ParentRow>("fk", [row => row.Id], parent => parent.Ignored)).Throws<ArgumentException>();
        await Assert.That(() => table.AddColumn(row => row.Name.Length, ColumnType.Integer)).Throws<ArgumentException>();
        await Assert.That(() => table.DropColumn<string>(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks defaults and constraint inputs are immutable snapshots, and literal changes do not hit stale SQL.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CacheShapesIncludeOperationOptionsAndLiteralValues()
    {
        var cache = new MemoryQueryCache();
        var factory = new SqlQueryBuilder(new PostgreSqlDialect(), cache, new DictionaryMetadataCache());
        var start = factory.CreateAlterTable();
        var table = start.Table("Rows");
        var column = table.AddColumn("Data", ColumnType.Binary);
        var bytes = new byte[] { 0, 255 };
        var defaulted = column.Default(bytes);
        bytes[0] = 42;
        var plain = column.Build();
        var snapshot = defaulted.Build();
        await Assert.That(snapshot.Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Data\" BYTEA DEFAULT (decode('00FF', 'hex'))");
        await Assert.That(plain.Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Data\" BYTEA");
        await Assert.That(ReferenceEquals(defaulted.Build().Sql, snapshot.Sql)).IsTrue();
        await Assert.That(column.Default(new byte[] { 1 }).Build().Sql).IsNotEqualTo(snapshot.Sql);
        start.Table("Other");
        await Assert.That(defaulted.Build().Sql).IsEqualTo(snapshot.Sql);
        await Assert.That(table.ChangeColumn("Data", ColumnType.Binary, true).Build().Sql).IsNotEqualTo(plain.Sql);
        await Assert.That(table.AddColumn("Text", ColumnType.Text, length: 10).Build().Sql)
            .IsNotEqualTo(table.AddColumn("Text", ColumnType.Text, length: 20).Build().Sql);
        await Assert.That(table.ChangeColumn("Text", ColumnType.Text, true).Build().Sql)
            .IsNotEqualTo(table.ChangeColumn("Text", ColumnType.Text, false).Build().Sql);
        await Assert.That(table.RenameColumn("A", "B").Build().Sql).IsNotEqualTo(table.RenameColumn("A", "C").Build().Sql);
        await Assert.That(table.RenameTable("B").Build().Sql).IsNotEqualTo(table.RenameTable("C").Build().Sql);
        string[] names = ["Id", "Part"];
        string[] references = ["A", "B"];
        var foreign = table.AddForeignKey("fk", names, "Parents", references);
        var unique = table.AddUnique("uq", names);
        names[0] = "Mutated";
        references[0] = "Mutated";
        await Assert.That(foreign.Build().Sql).IsEqualTo(
            "ALTER TABLE \"Rows\" ADD CONSTRAINT \"fk\" FOREIGN KEY (\"Id\", \"Part\") REFERENCES \"Parents\" (\"A\", \"B\")");
        await Assert.That(unique.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"uq\" UNIQUE (\"Id\", \"Part\")");
        await Assert.That(table.AddForeignKey("fk", ["Id", "Part"], "Parents", "B", "A").Build().Sql).IsNotEqualTo(foreign.Build().Sql);
        await Assert.That(table.AddUnique("uq", "Part", "Id").Build().Sql).IsNotEqualTo(unique.Build().Sql);
        var values = new[] { 1, 2 };
        var check = table.AddConstraint("ck", "Id", WhereOperator.In, values);
        values[0] = 42;
        await Assert.That(check.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"ck\" CHECK (\"Id\" IN (1, 2))");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.In, new[] { 1, 3 }).Build().Sql).IsNotEqualTo(check.Build().Sql);
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.Between, 1, 3).Build().Sql).IsNotEqualTo(check.Build().Sql);
        var mysql = new SqlQueryBuilder(new MySqlDialect(), cache, new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        await Assert.That(mysql.AddColumn("Data", ColumnType.Binary).Build().Sql).IsEqualTo("ALTER TABLE `Rows` ADD COLUMN `Data` BLOB");
        await Assert.That(mysql.DropConstraint("key", TableConstraintType.Unique).Build().Sql)
            .IsNotEqualTo(mysql.DropConstraint("key", TableConstraintType.ForeignKey).Build().Sql);
    }

    /// <summary>Checks typed column options reach every dialect and participate in cached SQL.</summary>
    /// <param name="dialectIndex">SQLite, PostgreSQL, or MySQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task TypedColumnOptionsArePreservedAcrossDialects(int dialectIndex)
    {
        ISqlDialect dialect = dialectIndex switch
        {
            0 => new SqliteDialect(),
            1 => new PostgreSqlDialect(),
            2 => new MySqlDialect(),
            _ => throw new ArgumentOutOfRangeException(nameof(dialectIndex)),
        };
        var factory = new SqlQueryBuilder(dialect, new MemoryQueryCache(), new DictionaryMetadataCache());
        var table = factory.CreateAlterTable<MappedRow>();
        var prefix = "ALTER TABLE " + dialect.QuoteIdentifier("people\"rows") + " ";
        var id = dialect.QuoteIdentifier("row_id");
        var name = dialect.QuoteIdentifier("display\"name");
        var numeric = dialectIndex == 2 ? "DECIMAL" : "NUMERIC";
        var addition = table.AddColumn(row => row.Id, ColumnType.Decimal, nullable: false, precision: 12, scale: 2).Default(1.25m).Build();
        var defaultSql = dialectIndex == 0 ? " DEFAULT 1.25" : " DEFAULT (1.25)";
        await Assert.That(addition.Sql).IsEqualTo(prefix + "ADD COLUMN " + id + " " + numeric + "(12, 2) NOT NULL" + defaultSql);
        var textType = dialectIndex == 0 ? "TEXT" : "VARCHAR(100)";
        await Assert.That(table.AddColumn(row => row.Name, ColumnType.Text, length: 100).Build().Sql)
            .IsEqualTo(prefix + "ADD COLUMN " + name + " " + textType);
        await Assert.That(table.AddColumn(row => row.Id, ColumnType.Decimal, nullable: false, precision: 14, scale: 3).Default(1.25m).Build().Sql)
            .IsEqualTo(prefix + "ADD COLUMN " + id + " " + numeric + "(14, 3) NOT NULL" + defaultSql);
        if (dialectIndex == 0)
        {
            await Assert.That(table.SetNullable(row => row.Name, false).Build().Sql)
                .IsEqualTo(prefix + "ALTER COLUMN " + name + " SET NOT NULL");
            return;
        }

        var changed = table.ChangeColumn(row => row.Id, ColumnType.Decimal, nullable: true, precision: 14, scale: 3).Default(1.25m).Build();
        await Assert.That(changed.Sql).IsEqualTo(dialectIndex == 2
            ? prefix + "MODIFY COLUMN " + id + " DECIMAL(14, 3) DEFAULT (1.25)"
            : prefix + "ALTER COLUMN " + id + " TYPE NUMERIC(14, 3), ALTER COLUMN " + id + " DROP NOT NULL, ALTER COLUMN " + id + " SET DEFAULT (1.25)");
        if (dialectIndex == 1)
        {
            await Assert.That(table.ChangeColumnType(row => row.Id, ColumnType.Decimal, precision: 14, scale: 3).Build().Sql)
                .IsEqualTo(prefix + "ALTER COLUMN " + id + " TYPE NUMERIC(14, 3)");
            await Assert.That(table.ChangeColumnType(row => row.Name, ColumnType.Text, length: 100).Build().Sql)
                .IsEqualTo(prefix + "ALTER COLUMN " + name + " TYPE VARCHAR(100)");
        }
    }

    /// <summary>Executes nullable additions with binary, numeric, and NULL defaults on existing rows.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SqliteLiteralDefaultsPopulateExistingRows(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var table = new SqlQueryBuilder(new SqliteDialect(), cache, new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        var bytes = new byte[] { 0, 255 };
        var binary = table.AddColumn("Data", ColumnType.Binary).Default(bytes);
        bytes[0] = 42;
        var amount = table.AddColumn("Amount", ColumnType.Decimal, precision: 8, scale: 2).Default(-1.25m);
        var optional = table.AddColumn("Optional", ColumnType.Integer).Default(null);
        await Assert.That(binary.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Data\" BLOB DEFAULT X'00FF'");
        await Assert.That(amount.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Amount\" NUMERIC(8, 2) DEFAULT -1.25");
        await Assert.That(optional.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Optional\" INTEGER DEFAULT NULL");

        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Rows (Id INTEGER); INSERT INTO Rows VALUES (7)";
        command.ExecuteNonQuery();
        foreach (var addition in new[] { binary, amount, optional })
        {
            var query = addition.Build();
            await Assert.That(query.Parameters.Count).IsEqualTo(0);
            command.CommandText = query.Sql;
            command.ExecuteNonQuery();
        }

        command.CommandText = "SELECT hex(Data), Amount, Optional FROM Rows WHERE Id = 7";
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetString(0)).IsEqualTo("00FF");
            await Assert.That(reader.GetDecimal(1)).IsEqualTo(-1.25m);
            await Assert.That(reader.IsDBNull(2)).IsTrue();
        }

        command.CommandText = "INSERT INTO Rows (Id) VALUES (8); SELECT count(*) FROM Rows WHERE hex(Data) = '00FF' AND Amount = -1.25 AND Optional IS NULL";
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(2);
    }

    /// <summary>Checks literal CHECK rendering for every scalar comparison and both NULL predicates.</summary>
    /// <param name="mysql">Whether to use MySQL literals.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CheckScalarOperatorsRenderTheirSqlPredicates(bool mysql)
    {
        ISqlDialect dialect = mysql ? new MySqlDialect() : new PostgreSqlDialect();
        var table = new SqlQueryBuilder(dialect, new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        var prefix = "ALTER TABLE " + dialect.QuoteIdentifier("Rows") + " ADD CONSTRAINT " + dialect.QuoteIdentifier("ck") + " CHECK (" + dialect.QuoteIdentifier("Id") + " ";
        (WhereOperator Operator, string Sql)[] comparisons =
        [
            (WhereOperator.Equal, "= 5"),
            (WhereOperator.NotEqual, "<> 5"),
            (WhereOperator.GreaterThan, "> 5"),
            (WhereOperator.GreaterThanOrEqual, ">= 5"),
            (WhereOperator.LessThan, "< 5"),
            (WhereOperator.LessThanOrEqual, "<= 5"),
        ];
        foreach (var (comparison, sql) in comparisons)
        {
            await Assert.That(table.AddConstraint("ck", "Id", comparison, 5).Build().Sql).IsEqualTo(prefix + sql + ")");
        }

        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.NotEqual, DBNull.Value).Build().Sql).IsEqualTo(prefix + "IS NOT NULL)");
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.IsNull).Build().Sql).IsEqualTo(prefix + "IS NULL)");
        var pattern = mysql ? "CONVERT(X'41646125' USING utf8mb4)" : "'Ada%'";
        await Assert.That(table.AddConstraint("ck", "Id", WhereOperator.Like, "Ada%").Build().Sql).IsEqualTo(prefix + "LIKE " + pattern + ")");
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.Equal, 5, 10)).Throws<ArgumentException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.GreaterThan, DBNull.Value)).Throws<ArgumentNullException>();
        await Assert.That(() => table.AddConstraint("ck", "Id", WhereOperator.IsNull, 5)).Throws<ArgumentException>();
    }

    /// <summary>Checks binary IN elements and BETWEEN bounds are copied before callers mutate them.</summary>
    /// <param name="mysql">Whether to use MySQL binary literals.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BinaryCheckValuesAreSnapshottedBeforeRendering(bool mysql)
    {
        ISqlDialect dialect = mysql ? new MySqlDialect() : new PostgreSqlDialect();
        var table = new SqlQueryBuilder(dialect, new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        var lower = new byte[] { 1 };
        var upper = new byte[] { 255 };
        var between = table.AddConstraint("ck", "Data", WhereOperator.Between, lower, upper);
        object[] values = [lower, upper];
        var included = table.AddConstraint("ck", "Data", WhereOperator.In, values);
        lower[0] = 42;
        upper[0] = 42;
        values[0] = new byte[] { 42 };
        var prefix = "ALTER TABLE " + dialect.QuoteIdentifier("Rows") + " ADD CONSTRAINT " + dialect.QuoteIdentifier("ck") + " CHECK (" + dialect.QuoteIdentifier("Data");
        var low = mysql ? "X'01'" : "decode('01', 'hex')";
        var high = mysql ? "X'FF'" : "decode('FF', 'hex')";
        var snapshot = between.Build();
        await Assert.That(snapshot.Sql).IsEqualTo(prefix + " BETWEEN " + low + " AND " + high + ")");
        await Assert.That(included.Build().Sql).IsEqualTo(prefix + " IN (" + low + ", " + high + "))");
        await Assert.That(ReferenceEquals(between.Build().Sql, snapshot.Sql)).IsTrue();
        await Assert.That(table.AddConstraint("ck", "Data", WhereOperator.Between, lower, upper).Build().Sql).IsNotEqualTo(snapshot.Sql);
    }

    /// <summary>Checks omitted/default NULL, replacement defaults, key kinds, and referenced tables have independent SQL shapes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefaultAndConstraintChangesCannotReuseStaleSql()
    {
        var table = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache()).CreateAlterTable().Table("Rows");
        var column = table.AddColumn("Id", ColumnType.Integer);
        var plain = column.Build();
        var nullDefault = column.Default(null).Build();
        await Assert.That(nullDefault.Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Id\" INTEGER DEFAULT (NULL)");
        await Assert.That(nullDefault.Sql).IsNotEqualTo(plain.Sql);
        await Assert.That(ReferenceEquals(column.Default(DBNull.Value).Build().Sql, nullDefault.Sql)).IsTrue();
        var original = column.Default(7);
        var changed = original.Default(8);
        await Assert.That(original.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Id\" INTEGER DEFAULT (7)");
        await Assert.That(changed.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Id\" INTEGER DEFAULT (8)");
        await Assert.That(() => original.Default("invalid")).Throws<ArgumentException>();
        await Assert.That(original.Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD COLUMN \"Id\" INTEGER DEFAULT (7)");
        await Assert.That(column.Build().Sql).IsEqualTo(plain.Sql);
        await Assert.That(table.AddPrimaryKey("key", "Id").Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"key\" PRIMARY KEY (\"Id\")");
        await Assert.That(table.AddUnique("key", "Id").Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"key\" UNIQUE (\"Id\")");
        await Assert.That(table.AddUnique("other_key", "Id").Build().Sql).IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"other_key\" UNIQUE (\"Id\")");
        var first = table.AddForeignKey("fk", ["Id"], "Parents", "Id").Build();
        await Assert.That(table.AddForeignKey("fk", ["Id"], "OtherParents", "Id").Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"fk\" FOREIGN KEY (\"Id\") REFERENCES \"OtherParents\" (\"Id\")");
        await Assert.That(table.AddForeignKey("other_fk", ["Id"], "Parents", "Id").Build().Sql)
            .IsEqualTo("ALTER TABLE \"Rows\" ADD CONSTRAINT \"other_fk\" FOREIGN KEY (\"Id\") REFERENCES \"Parents\" (\"Id\")");
        await Assert.That(ReferenceEquals(table.AddForeignKey("fk", ["Id"], "Parents", "Id").Build().Sql, first.Sql)).IsTrue();
    }

    /// <summary>Checks invalid input does not corrupt a reusable operation builder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidDefinitionsAndConstraintListsAreRejectedAtomically()
    {
        var factory = new SqlQueryBuilder(new MySqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
        await Assert.That(() => factory.CreateAlterTable().Table(" ")).Throws<ArgumentException>();
        await Assert.That(() => ((IAlterTableOperationsQueryBuilder)factory.CreateAlterTable()).DropColumn("Id")).Throws<InvalidOperationException>();
        var table = factory.CreateAlterTable().Table("Rows");
        await Assert.That(() => ((IAlterTableColumnQueryBuilder)table.RenameTable("OtherRows")).Default(1)).Throws<InvalidOperationException>();
        await Assert.That(() => table.DropColumn(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => table.RenameColumn("Id", " ")).Throws<ArgumentException>();
        await Assert.That(() => table.RenameTable(" ")).Throws<ArgumentException>();
        await Assert.That(() => table.AddColumn("Id", (ColumnType)999)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => table.AddColumn("Id", ColumnType.Integer, length: 10)).Throws<ArgumentException>();
        await Assert.That(() => table.ChangeColumn("Id", ColumnType.Decimal, false, precision: 0)).Throws<ArgumentException>();
        await Assert.That(() => table.AddColumn("Id", ColumnType.Decimal, precision: 66).Build()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => table.AddColumn("Id", ColumnType.Interval).Build()).Throws<NotSupportedException>();
        await Assert.That(() => table.AddColumn("Id", ColumnType.Integer).Default("invalid")).Throws<ArgumentException>();
        await Assert.That(() => table.AddPrimaryKey(" ", "Id")).Throws<ArgumentException>();
        await Assert.That(() => table.AddUnique("uq")).Throws<ArgumentException>();
        await Assert.That(() => table.AddUnique("uq", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => table.AddUnique("uq", "Id", "id")).Throws<ArgumentException>();
        await Assert.That(() => table.AddForeignKey("fk", ["Id"], " ", "Id")).Throws<ArgumentException>();
        await Assert.That(() => table.AddForeignKey("fk", ["Id"], "Parents", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => table.AddForeignKey("fk", ["Id"], "Parents", "Id", "id")).Throws<ArgumentException>();
        await Assert.That(() => table.AddForeignKey("fk", ["Id", "Part"], "Parents", "Id")).Throws<ArgumentException>();
        await Assert.That(() => table.DropConstraint("ck", (TableConstraintType)999)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(table.AddUnique("uq", "Id").Build().Sql).IsEqualTo("ALTER TABLE `Rows` ADD CONSTRAINT `uq` UNIQUE (`Id`)");
        await Assert.That(table.RenameColumn("old`column", "new`column").Build().Sql)
            .IsEqualTo("ALTER TABLE `Rows` RENAME COLUMN `old``column` TO `new``column`");
    }

    /// <summary>Provides escaped table and column mappings.</summary>
    [Table("people\"rows")]
    private sealed class MappedRow
    {
        /// <summary>Gets or sets the key.</summary>
        [Column("row_id")]
        public int Id { get; set; }

        /// <summary>Gets or sets the label.</summary>
        [Column("display\"name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets an unmapped label.</summary>
        [NotMapped]
        public string Ignored { get; set; } = string.Empty;
    }

    /// <summary>Provides a mapped foreign-key target.</summary>
    [Table("parent\"rows")]
    private sealed class ParentRow
    {
        /// <summary>Gets or sets the referenced key.</summary>
        [Column("parent_id")]
        public int Id { get; set; }

        /// <summary>Gets or sets an unmapped key.</summary>
        [NotMapped]
        public int Ignored { get; set; }
    }
}
