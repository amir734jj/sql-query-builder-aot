// This file is part of SqlQueryBuilderAot.

namespace Core.IntegrationTests;

using System.Linq.Expressions;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Output;

public sealed partial class DatabaseIntegrationTests
{
    /// <summary>Checks scalar features against real database results with and without SQL caching.</summary>
    /// <param name="database">The database engine.</param>
    /// <param name="cached">Whether to cache SQL layouts.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("sqlite", false, Categories = ["sqlite"])]
    [Arguments("sqlite", true, Categories = ["sqlite"])]
    [Arguments("postgres", false, Categories = ["postgres"])]
    [Arguments("postgres", true, Categories = ["postgres"])]
    [Arguments("mariadb", false, Categories = ["mariadb"])]
    [Arguments("mariadb", true, Categories = ["mariadb"])]
    public async Task ExtendedExpressionsExecuteAcrossDatabases(string database, bool cached)
    {
        var configuration = CreateDatabase(database);
        await using var connection = configuration.Connection;
        await connection.OpenAsync();
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(configuration.Dialect, cache);
        var table = "expressions_" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(
            connection,
            factory.CreateTable<ExpressionIntegrationRow>(table)
                .Column(row => row.Id, ColumnType.Integer)
                .Column(row => row.Score, ColumnType.Integer)
                .Column(row => row.Active, ColumnType.Boolean, nullable: false)
                .Column(row => row.Price, ColumnType.Decimal, precision: 12, scale: 4)
                .Column(row => row.Number, ColumnType.Double)
                .Column(row => row.Flags, ColumnType.Integer)
                .Column(row => row.WideFlags, ColumnType.BigInt)
                .Column(row => row.Name, ColumnType.Text)
                .Column(row => row.CreatedAt, ColumnType.Timestamp)
                .PrimaryKey(row => row.Id).Build());
        var prices = new[] { -2.5m, -1.25m, 1.25m, 2.5m };
        var flags = new[] { int.MinValue, -1, 0, int.MaxValue };
        var wideFlags = new[] { long.MinValue, -1L, 0L, long.MaxValue };
        var timestamp = new DateTime(2024, 1, 31, 12, 0, 0);
        const string name = "a-A-a O'Brien \u00e9_%";
        try
        {
            for (var index = 0; index < prices.Length; index++)
            {
                await ExecuteAsync(
                    connection,
                    factory.CreateInsert().Into(table)
                        .Value("Id", index + 1).Value("Score", index % 2 == 0 ? null : 5)
                        .Value("Active", index % 2 == 0).Value("Price", prices[index]).Value("Number", (double)prices[index])
                        .Value("Flags", flags[index]).Value("WideFlags", wideFlags[index])
                        .Value("Name", name).Value("CreatedAt", timestamp).Build());
            }

            var multiplier = 1.2m;
            var mask = 4;
            var enabled = true;
            var offset = 0.25;
            int? missing = null;
            IBuiltQuery? original = null;
            foreach (var factor in new[] { 1.2m, 2m })
            {
                multiplier = factor;
                offset = factor == 1.2m ? 0.25 : -0.25;
                var query = ExpressionSource(factory, table).OrderBy(row => row.Id)
                    .Select(row => new
                    {
                        row.Id,
                        Product = row.Price * multiplier,
                        DefaultScore = row.Score.GetValueOrDefault(),
                        Score = row.Score.GetValueOrDefault(7),
                        HasScore = row.Score.HasValue,
                        Choice = enabled && (row.Active || row.Score.HasValue) && !(row.Score > 3) ? 1 : 0,
                        Missing = row.Score == missing ? 1 : 0,
                        Even = Math.Round(row.Price, 1),
                        Away = Math.Round(row.Price, 1, MidpointRounding.AwayFromZero),
                        Floor = Math.Floor(row.Number + offset),
                        Ceiling = Math.Ceiling(row.Number + offset),
                        Truncate = Math.Truncate(row.Number + offset),
                        And = row.Flags & mask,
                        Or = row.Flags | mask,
                        Xor = row.Flags ^ mask,
                        Not = ~row.Flags,
                        WideXor = row.WideFlags ^ -1L,
                        WideNot = ~row.WideFlags,
                        Replaced = row.Name.Replace("a", "X"),
                        Removed = row.Name.Replace("a", (string?)null),
                        Later = row.CreatedAt.AddHours(-1.5).AddMinutes(30).AddSeconds(5),
                        NullableXor = (row.Score ^ mask).GetValueOrDefault(-1),
                        ReplacedCharacter = row.Name.Replace('a', 'X'),
                        Large = Math.Round(4503599627370497d),
                        VeryLarge = Math.Truncate(-1e20),
                        EvenDouble = Math.Round(row.Number),
                        AwayDouble = Math.Round(row.Number, MidpointRounding.AwayFromZero),
                    }).Build();
                original ??= query;
                await using var command = connection.CreateCommand();
                SetCommand(command, query);
                await using var reader = await command.ExecuteReaderAsync();
                for (var index = 0; index < prices.Length; index++)
                {
                    await Assert.That(await reader.ReadAsync()).IsTrue();
                    await Assert.That(reader.GetInt32(0)).IsEqualTo(index + 1);
                    await Assert.That(reader.GetDecimal(1)).IsEqualTo(prices[index] * factor);
                    await Assert.That(reader.GetInt32(2)).IsEqualTo(index % 2 == 0 ? 0 : 5);
                    await Assert.That(reader.GetInt32(3)).IsEqualTo(index % 2 == 0 ? 7 : 5);
                    await Assert.That(reader.GetBoolean(4)).IsEqualTo(index % 2 != 0);
                    await Assert.That(reader.GetInt32(5)).IsEqualTo(index % 2 == 0 ? 1 : 0);
                    await Assert.That(reader.GetInt32(6)).IsEqualTo(index % 2 == 0 ? 1 : 0);
                    var tolerance = database == "sqlite" ? 0.000000000001m : 0m;
                    await Assert.That(Math.Abs(reader.GetDecimal(7) - Math.Round(prices[index], 1))).IsLessThanOrEqualTo(tolerance);
                    await Assert.That(Math.Abs(reader.GetDecimal(8) - Math.Round(prices[index], 1, MidpointRounding.AwayFromZero))).IsLessThanOrEqualTo(tolerance);
                    await Assert.That(reader.GetDouble(9)).IsEqualTo(Math.Floor((double)prices[index] + offset));
                    await Assert.That(reader.GetDouble(10)).IsEqualTo(Math.Ceiling((double)prices[index] + offset));
                    await Assert.That(reader.GetDouble(11)).IsEqualTo(Math.Truncate((double)prices[index] + offset));
                    await Assert.That(reader.GetInt32(12)).IsEqualTo(flags[index] & mask);
                    await Assert.That(reader.GetInt32(13)).IsEqualTo(flags[index] | mask);
                    await Assert.That(reader.GetInt32(14)).IsEqualTo(flags[index] ^ mask);
                    await Assert.That(reader.GetInt32(15)).IsEqualTo(~flags[index]);
                    await Assert.That(reader.GetInt64(16)).IsEqualTo(wideFlags[index] ^ -1L);
                    await Assert.That(reader.GetInt64(17)).IsEqualTo(~wideFlags[index]);
                    await Assert.That(reader.GetString(18)).IsEqualTo(name.Replace("a", "X"));
                    await Assert.That(reader.GetString(19)).IsEqualTo(name.Replace("a", (string?)null));
                    await Assert.That(reader.GetDateTime(20)).IsEqualTo(timestamp.AddHours(-1.5).AddMinutes(30).AddSeconds(5));
                    await Assert.That(reader.GetInt32(21)).IsEqualTo(index % 2 == 0 ? -1 : 5 ^ mask);
                    await Assert.That(reader.GetString(22)).IsEqualTo(name.Replace('a', 'X'));
                    await Assert.That(Convert.ToDouble(reader.GetValue(23))).IsEqualTo(Math.Round(4503599627370497d));
                    await Assert.That(Convert.ToDouble(reader.GetValue(24))).IsEqualTo(Math.Truncate(-1e20));
                    await Assert.That(Convert.ToDouble(reader.GetValue(25))).IsEqualTo(Math.Round((double)prices[index]));
                    await Assert.That(Convert.ToDouble(reader.GetValue(26))).IsEqualTo(Math.Round((double)prices[index], MidpointRounding.AwayFromZero));
                }

                await Assert.That(await reader.ReadAsync()).IsFalse();
            }

            await using (var command = connection.CreateCommand())
            {
                SetCommand(command, original!);
                await using var reader = await command.ExecuteReaderAsync();
                await Assert.That(await reader.ReadAsync()).IsTrue();
                await Assert.That(reader.GetDecimal(1)).IsEqualTo(prices[0] * 1.2m);
            }

            var filtered = ExpressionSource(factory, table)
                .Where(row => row.Score.GetValueOrDefault(7) == 7 && (row.Flags & mask) == 0
                    && Math.Round(row.Price, 1) > 0 && row.Name.Replace("a", "X") == "X-A-X O'Brien \u00e9_%")
                .OrderBy(row => row.Price * multiplier).Select(row => row.Id, row => row.Name).Build();
            await AssertRowsAsync(connection, filtered, (3, name));
        }
        finally
        {
            await ExecuteAsync(connection, factory.CreateDropTable().Table(table).IfExists().Build());
        }
    }

    /// <summary>Rejects unsafe captured expressions and invalid rounding arguments without executing user code.</summary>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Category("sqlite")]
    public async Task ExtendedExpressionsRejectGettersMethodsAndInvalidArguments()
    {
        var configuration = CreateDatabase("sqlite");
        await using var connection = configuration.Connection;
        var factory = new SqlQueryBuilder(configuration.Dialect);
        var captured = new ThrowingCapturedValue();
        Expression<Func<ExpressionIntegrationRow, object>> getter = row => row.Price * captured.Value;
        Expression<Func<ExpressionIntegrationRow, object>> method = row => row.Price * ThrowingCapturedValue.Read();
        Expression<Func<ExpressionIntegrationRow, object>> digits = row => Math.Round(row.Price, 29);
        Expression<Func<ExpressionIntegrationRow, object>> mode = row => Math.Round(row.Price, MidpointRounding.ToZero);
        Expression<Func<ExpressionIntegrationRow, object>> replace = row => row.Name.Replace(string.Empty, "x");
        Expression<Func<ExpressionIntegrationRow, object>> comparison = row => row.Name == "x" ? 1 : 0;
        await Assert.That(() => factory.CreateSelect<ExpressionIntegrationRow>().Select(getter, "Value").Build()).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<ExpressionIntegrationRow>().Select(method, "Value").Build()).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<ExpressionIntegrationRow>().Select(digits, "Value").Build()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => factory.CreateSelect<ExpressionIntegrationRow>().Select(mode, "Value").Build()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => factory.CreateSelect<ExpressionIntegrationRow>().Select(replace, "Value").Build()).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<ExpressionIntegrationRow>().Select(comparison, "Value").Build()).Throws<ArgumentException>();
    }

    private static ISelectQueryBuilder<ExpressionIntegrationRow> ExpressionSource(SqlQueryBuilder factory, string table)
        => factory.CreateSelect<ExpressionIntegrationRow>()
            .With("expression_source", source => source.Select("*").From(table))
            .FromCte("expression_source");

    private sealed class ThrowingCapturedValue
    {
        public decimal Value => throw new InvalidOperationException("The getter must not run.");

        public static decimal Read() => throw new InvalidOperationException("The method must not run.");
    }
}
