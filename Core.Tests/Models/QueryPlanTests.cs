// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Models;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Rendering.Plans;

/// <summary>Verifies the public plan and renderer boundary.</summary>
public sealed class QueryPlanTests
{
    /// <summary>Checks a plan can be rendered by a different dialect.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PlanCanRenderForAnotherDialect()
    {
        var plan = new SqlQueryBuilder(new PostgreSqlDialect())
            .CreateSelect()
            .Select("Id", "Name")
            .From("Users")
            .Where("Id", WhereOperator.GreaterThan, 10)
            .BuildPlan();

        var query = new SqlQueryRenderer(new SqliteDialect()).Render(plan);

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\", \"Name\" FROM \"Users\" WHERE \"Id\" > @p0");
        await Assert.That(query.Parameters[0].Value).IsEqualTo(10);
    }

    /// <summary>Checks schema plans use renderer-time dialect capabilities.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SchemaPlanRendersWithTargetDialect()
    {
        var plan = new SqlQueryBuilder(new PostgreSqlDialect())
            .CreateDropTable()
            .Table("Users")
            .IfExists()
            .BuildPlan();

        var query = new SqlQueryRenderer(new MySqlDialect()).Render(plan);

        await Assert.That(query.Sql).IsEqualTo("DROP TABLE IF EXISTS `Users`");
    }

    /// <summary>Checks every statement family can cross the plan/render boundary.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task EveryStatementKindCanRender()
    {
        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var plans = new[]
        {
            builder.CreateSelect().Select("Id").From("Rows").BuildPlan(),
            builder.CreateInsert().Into("Rows").Value("Id", 1).BuildPlan(),
            builder.CreateUpdate().Table("Rows").Set("Id", 2).AllowAllRows().BuildPlan(),
            builder.CreateDelete().From("Rows").AllowAllRows().BuildPlan(),
            builder.CreateTable().Table("Rows").Column("Id", ColumnType.Integer, nullable: false).BuildPlan(),
            builder.CreateIndex("IX_Rows_Id").Table("Rows").Column("Id").BuildPlan(),
            builder.CreateAlterTable().Table("Rows").DropColumn("Legacy").BuildPlan(),
            builder.CreateDropTable().Table("Rows").BuildPlan(),
            builder.CreateDropIndex("IX_Rows_Id").Table("Rows").BuildPlan(),
        };
        var renderer = new SqlQueryRenderer(new PostgreSqlDialect());

        foreach (var plan in plans)
        {
            var query = renderer.Render(plan);
            await Assert.That(query.Sql).IsNotNullOrEmpty();
        }
    }

    /// <summary>Checks a renderer can explicitly remove provably redundant query parts.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeRemovesConstantPredicatesAndZeroOffset()
    {
        var plan = new SqlQueryBuilder(new PostgreSqlDialect())
            .CreateSelect<PlanRow>()
            .Select([row => row.Id])
            .Where(row => true)
            .Limit(10)
            .Offset(0)
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new PostgreSqlDialect());
        var optimizer = new QueryPlanOptimizer();

        var optimized = optimizer.Optimize(plan);
        var query = renderer.Render(optimized);
        var original = renderer.Render(plan);

        await Assert.That(query.Sql).IsEqualTo("SELECT \"Id\" FROM \"plan_rows\" LIMIT @p0");
        await Assert.That(original.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" WHERE 1 = 1 LIMIT @p0 OFFSET @p1");
        await Assert.That(ReferenceEquals(optimized, plan)).IsFalse();
    }

    /// <summary>Checks unused derived-table projections are pruned without changing the outer query.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task OptimizePrunesUnusedDerivedProjection()
    {
        var plan = new SqlQueryBuilder(new PostgreSqlDialect())
            .CreateSelect<PlanRow>()
            .Select(row => new { row.Id, row.Name })
            .Select(result => result.Id)
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new PostgreSqlDialect());
        var optimizer = new QueryPlanOptimizer();

        var query = renderer.Render(optimizer.Optimize(plan));

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"projection\".\"Id\" FROM (SELECT \"Id\" AS \"Id\" FROM \"plan_rows\") AS \"projection\"");
    }

    /// <summary>Preserves all potentially referenced derived columns when raw SQL is present.</summary>
    /// <param name="shape">The raw SQL location.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task OptimizeKeepsDerivedColumnsReferencedByRawSql(int shape)
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var builder = factory.CreateSelect();
        if (shape == 3)
        {
            builder.SelectColumn("Id", "d").From("plan_rows", "r")
                .JoinSubquery(JoinType.Cross, sub => sub.Select("Id", "Name", "Unused").From("plan_rows"), "d")
                .WhereRaw("\"d\".\"Name\" = {0}", "Ada");
        }
        else
        {
            builder.SelectColumn("Id", "d")
                .FromSubquery(sub => sub.Select("Id", "Name", "Unused").From("plan_rows"), "d");
            if (shape == 0)
            {
                builder.WhereRaw("\"d\".\"Name\" = {0}", "Ada");
            }
            else if (shape == 1)
            {
                builder.SelectRaw("length(\"d\".\"Name\")", "NameLength");
            }
            else
            {
                builder.WhereExists(sub => sub.From("joined_rows", "j")
                    .WhereRaw("\"d\".\"Name\" = {0}", "Ada"));
            }
        }

        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var plan = builder.BuildPlan();
        var original = renderer.Render(plan);
        var optimized = renderer.Render(new QueryPlanOptimizer().Optimize(plan));
        await Assert.That(optimized.Sql).Contains("(SELECT \"Id\", \"Name\", \"Unused\" FROM \"plan_rows\") AS \"d\"");
        await using var connection = await CreatePlanDatabase();
        await Assert.That(await ReadIds(connection, optimized)).IsEqualTo(await ReadIds(connection, original));
    }

    /// <summary>Removes repeated AND terms and OR branches without changing operator precedence.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeDeduplicatesPredicatesWithinBranches()
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect()
            .Select("Id").From("plan_rows")
            .Where("Id", WhereOperator.Equal, 1)
            .AndWhere("Id", WhereOperator.Equal, 1)
            .OrWhere("Id", WhereOperator.Equal, 2)
            .AndWhere("Id", WhereOperator.Equal, 1)
            .OrWhere("Id", WhereOperator.Equal, 1)
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());

        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" WHERE \"Id\" = @p0 OR \"Id\" = @p1 AND \"Id\" = @p2");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("1,2,1");
        await Assert.That(renderer.Render(plan).Parameters.Count).IsEqualTo(5);
    }

    /// <summary>Deduplicates equivalent nested groups while preserving differently typed parameters.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeComparesGroupsAndParameterTypes()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var renderer = new SqlQueryRenderer(new PostgreSqlDialect());
        var optimizer = new QueryPlanOptimizer();
        var grouped = factory.CreateSelect<PlanRow>().Select([row => row.Id])
            .Where(row => row.Id > 1 && row.Name == "Ada")
            .OrWhere(row => row.Id > 1 && row.Name == "Ada")
            .BuildPlan();
        var query = renderer.Render(optimizer.Optimize(grouped));

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" WHERE (\"Id\" > @p0 AND \"Name\" = @p1)");
        await Assert.That(query.Parameters.Count).IsEqualTo(2);

        var typed = factory.CreateSelect().Select("Id").From("plan_rows")
            .Where("Id", WhereOperator.Equal, 1)
            .AndWhere("Id", WhereOperator.Equal, 1L)
            .BuildPlan();
        var typedQuery = renderer.Render(optimizer.Optimize(typed));
        await Assert.That(typedQuery.Parameters.Count).IsEqualTo(2);
        await Assert.That(typedQuery.Parameters[0].Value.GetType()).IsEqualTo(typeof(int));
        await Assert.That(typedQuery.Parameters[1].Value.GetType()).IsEqualTo(typeof(long));
    }

    /// <summary>Removes repeated string predicates across nested AND groups in a joined pipeline.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeDeduplicatesNestedStringPredicates()
    {
        var pipeline = new SqlQueryPipeline(new SqliteDialect())
            .SetOptimizers(new QueryPlanOptimizer())
            .SetQueryCache(new DictionaryQueryCache())
            .SetMetadataCache(new DictionaryMetadataCache());
        static IQueryPlanBuilder Configure(SqlQueryBuilder builder) => builder.CreateSelect<PlanRow>()
            .Select("*")
            .Where(row => row.Name == "Ada")
            .AndWhere(row => row.Name.EndsWith("da") && row.Name.StartsWith("A") && row.Name.StartsWith("A"))
            .JoinAs<PlanRow, PlanRow>(JoinType.Left, "t0", "other", (row, other) => row.Name == other.Name);
        var plan = Configure(new SqlQueryBuilder()).BuildPlan();
        var original = new SqlQueryRenderer(new SqliteDialect()).Render(plan);
        var optimized = pipeline.Build(Configure);

        await Assert.That(original.Sql.Split("substr(\"t0\".\"Name\", 1", StringSplitOptions.None).Length - 1).IsEqualTo(2);
        await Assert.That(optimized.Sql.Split("substr(\"t0\".\"Name\", 1", StringSplitOptions.None).Length - 1).IsEqualTo(1);
        await Assert.That(optimized.Sql.Contains("LEFT JOIN", StringComparison.Ordinal)).IsTrue();
        await Assert.That(optimized.Parameters.Count).IsLessThan(original.Parameters.Count);
        await using var connection = await CreatePlanDatabase();
        await Assert.That(await ReadIds(connection, optimized)).IsEqualTo("1");
        await Assert.That(await ReadIds(connection, original)).IsEqualTo(await ReadIds(connection, optimized));
    }

    /// <summary>Deduplicates supported arithmetic and function predicates while retaining unsafe expressions.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeDeduplicatesSafeArithmeticPredicates()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var cases = new (Expression<Func<PlanRow, bool>> Predicate, int Parameters, int OtherParameters, string Expected)[]
        {
            (row => row.Id * 2 > 2 && row.Id * 2 > 2, 2, 2, "2,3"),
            (row => row.Id + 1 > row.Unused && row.Id + 1 > row.Unused, 1, 1, string.Empty),
            (row => row.Name.Contains("a") && row.Name.Contains("a"), 1, 1, "1,2"),
            (row => row.Name.StartsWith("A") && row.Name.StartsWith("A"), 2, 2, "1"),
            (row => row.Name.EndsWith("e") && row.Name.EndsWith("e"), 3, 2, "2"),
            (row => row.Name.StartsWith("A") && row.Name.EndsWith("A"), 5, 4, string.Empty),
            (row => row.Name.Replace("a", "x").Contains("x") && row.Name.Replace("a", "x").Contains("x"), 3, 3, "1,2"),
            (row => Math.Floor(row.Real) > 1 && Math.Floor(row.Real) > 1, 1, 1, "2,3"),
            (row => Math.Ceiling(row.Real) > 1 && Math.Ceiling(row.Real) > 1, 1, 1, "1,2,3"),
            (row => Math.Truncate(row.Real) > 1 && Math.Truncate(row.Real) > 1, 1, 1, "2,3"),
            (row => row.Id / 2 > 0 && row.Id / 2 > 0, 4, 4, "2,3"),
            (row => row.Id * 2 > 2 && row.Id * 3 > 2, 4, 4, "2,3"),
        };
        await using var connection = await CreatePlanDatabase();

        foreach (var (predicate, parameters, otherParameters, expected) in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).BuildPlan();
            var original = renderer.Render(plan);
            var query = renderer.Render(optimizer.Optimize(plan));

            await Assert.That(query.Parameters.Count).IsEqualTo(parameters);
            await Assert.That(await ReadIds(connection, original)).IsEqualTo(expected);
            await Assert.That(await ReadIds(connection, query)).IsEqualTo(expected);
            foreach (var dialect in new ISqlDialect[] { new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
            {
                var otherRenderer = new SqlQueryRenderer(dialect);
                await Assert.That(otherRenderer.Render(optimizer.Optimize(plan)).Parameters.Count).IsEqualTo(otherParameters);
            }
        }
    }

    /// <summary>Compares reordered conjunctions without confusing nested OR precedence.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeDeduplicatesReorderedConjunctions()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var reordered = factory.CreateSelect<PlanRow>().Select([row => row.Id])
            .Where(row => row.Id > 1 && row.Optional > 0)
            .OrWhere(row => row.Optional > 0 && row.Id > 1)
            .OrderBy(row => row.Id).BuildPlan();
        var distinct = factory.CreateSelect<PlanRow>().Select([row => row.Id])
            .Where(row => (row.Id > 1 || row.Optional > 0) && row.Name == "Ada")
            .OrWhere(row => row.Id > 1 || (row.Optional > 0 && row.Name == "Ada"))
            .OrderBy(row => row.Id).BuildPlan();
        var flat = factory.CreateSelect().Select("Id").From("plan_rows")
            .Where("Id", WhereOperator.GreaterThan, 1)
            .AndWhere("Optional", WhereOperator.GreaterThan, 0)
            .OrWhere("Optional", WhereOperator.GreaterThan, 0)
            .AndWhere("Id", WhereOperator.GreaterThan, 1)
            .OrderBy("Id").BuildPlan();
        await using var connection = await CreatePlanDatabase();

        var query = renderer.Render(optimizer.Optimize(reordered));
        await Assert.That(query.Parameters.Count).IsEqualTo(2);
        await Assert.That(await ReadIds(connection, query)).IsEqualTo("2");
        await Assert.That(await ReadIds(connection, renderer.Render(reordered))).IsEqualTo("2");
        var flatQuery = renderer.Render(optimizer.Optimize(flat));
        await Assert.That(flatQuery.Parameters.Count).IsEqualTo(2);
        await Assert.That(await ReadIds(connection, flatQuery)).IsEqualTo(
            await ReadIds(connection, renderer.Render(flat)));

        var distinctQuery = renderer.Render(optimizer.Optimize(distinct));
        await Assert.That(distinctQuery.Parameters.Count).IsEqualTo(6);
        await Assert.That(await ReadIds(connection, distinctQuery)).IsEqualTo(
            await ReadIds(connection, renderer.Render(distinct)));
    }

    /// <summary>Compares arithmetic and function expressions structurally when removing duplicates.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeDeduplicatesEquivalentScalarExpressions()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var cases = new Expression<Func<PlanRow, bool>>[]
        {
            row => row.Name.Replace("a", "b") == "Adb" && row.Name.Replace("a", "b") == "Adb",
            row => row.Name.Replace("a", "b").StartsWith("A") && row.Name.Replace("a", "b").StartsWith("A"),
            row => row.Id + 1 > 2 && row.Id + 1 > 2,
            row => row.Id + 1 < row.Unused + 1 && row.Id + 1 < row.Unused + 1,
        };
        await using var connection = await CreatePlanDatabase();
        foreach (var predicate in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).BuildPlan();
            var original = renderer.Render(plan);
            var optimized = renderer.Render(optimizer.Optimize(plan));

            await Assert.That(optimized.Parameters.Count).IsLessThan(original.Parameters.Count);
            await Assert.That(await ReadIds(connection, optimized)).IsEqualTo(await ReadIds(connection, original));
        }
    }

    /// <summary>Preserves distinct string predicates and OR branch boundaries.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeKeepsDistinctStringPredicatesAndOrBranches()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var cases = new Expression<Func<PlanRow, bool>>[]
        {
            row => row.Name.StartsWith("A") && row.Name.StartsWith("G"),
            row => row.Name.StartsWith("A") && row.Name.EndsWith("A"),
            row => row.Name.Replace("a", "b") == "Adb" && row.Name.Replace("a", "c") == "Adb",
            row => row.Name.Replace("a", "b").StartsWith("A") && row.Name.Replace("a", "c").StartsWith("A"),
            row => row.Id + 1 > 2 && row.Id + 2 > 2,
            row => (row.Name.StartsWith("A") || row.Id == 2) && row.Name.StartsWith("A"),
            row => row.Name.StartsWith("A") || (row.Name.StartsWith("A") && row.Name.EndsWith("a")),
        };
        await using var connection = await CreatePlanDatabase();
        foreach (var predicate in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).BuildPlan();
            var original = renderer.Render(plan);
            var optimized = renderer.Render(optimizer.Optimize(plan));

            await Assert.That(optimized.Sql).IsEqualTo(original.Sql);
            await Assert.That(await ReadIds(connection, optimized)).IsEqualTo(await ReadIds(connection, original));
        }

        var joined = factory.CreateSelect<PlanRow>()
            .JoinAs<PlanRow, PlanRow>(JoinType.Left, "t0", "other", (row, other) => row.Id == other.Id)
            .Where(pair => pair.Left.Name.StartsWith("A") && pair.Right.Name.StartsWith("A"))
            .SelectAs<PlanRow>("t0", row => row.Id)
            .BuildPlan();
        var originalJoin = renderer.Render(joined);
        var optimizedJoin = renderer.Render(optimizer.Optimize(joined));
        await Assert.That(optimizedJoin.Sql).IsEqualTo(originalJoin.Sql);
        await Assert.That(await ReadIds(connection, optimizedJoin)).IsEqualTo(await ReadIds(connection, originalJoin));
    }

    /// <summary>Does not infer string function results from equality with a different collation.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeKeepsStringPredicateImpliedByEquality()
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect<PlanRow>()
            .Select([row => row.Id])
            .Where(row => row.Name == "Ada" && row.Name.StartsWith("A"))
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var original = renderer.Render(plan);
        var optimized = renderer.Render(new QueryPlanOptimizer().Optimize(plan));
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var setup = connection.CreateCommand();
        setup.CommandText = """
            CREATE TABLE plan_rows (Id INTEGER, Name TEXT COLLATE NOCASE);
            INSERT INTO plan_rows VALUES (1, 'Ada'), (2, 'ada');
            """;
        await setup.ExecuteNonQueryAsync();

        await Assert.That(optimized.Sql).IsEqualTo(original.Sql);
        await Assert.That(await ReadIds(connection, optimized)).IsEqualTo("1");
        await Assert.That(await ReadIds(connection, original)).IsEqualTo(await ReadIds(connection, optimized));
    }

    /// <summary>Checks predicate rewrites preserve UNKNOWN for nullable database values.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Nullable int array initializers are inspected for SQL IN values; the expression trees are never compiled.")]
    public async Task OptimizePredicatesPreservesSqlNullSemantics()
    {
        var cases = new (Expression<Func<PlanRow, bool>> Predicate, string Operator, string Expected)[]
        {
            (row => !(!(row.Optional > 1) && true), ">", "2"),
            (row => new int?[] { 1 }.Contains(row.Optional), "=", "1"),
            (row => !new int?[] { 1 }.Contains(row.Optional), "<>", "2"),
            (row => row.Optional > 1 && row.Optional > 1, ">", "2"),
            (row => row.Optional > 1 || row.Optional > 1, ">", "2"),
        };
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        await using var connection = await CreatePlanDatabase();

        foreach (var (predicate, operation, expected) in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).BuildPlan();
            var original = renderer.Render(plan);
            var optimized = optimizer.Optimize(plan);
            var query = renderer.Render(optimized);

            foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
            {
                var rendered = new SqlQueryRenderer(dialect).Render(optimized);
                await Assert.That(rendered.Sql.Replace('`', '"')).IsEqualTo(
                    $"SELECT \"Id\" FROM \"plan_rows\" WHERE \"Optional\" {operation} @p0 ORDER BY \"Id\" ASC");
                await Assert.That(rendered.Parameters.Count).IsEqualTo(1);
                await Assert.That(rendered.Parameters[0].Value).IsEqualTo(1);
            }

            await Assert.That(await ReadIds(connection, original)).IsEqualTo(expected);
            await Assert.That(await ReadIds(connection, query)).IsEqualTo(expected);
        }
    }

    /// <summary>Preserves UNKNOWN when a captured NULL is compared or negated.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizePreservesCapturedNullComparisons()
    {
        int? missing = null;
        var present = 1;
        var cases = new Expression<Func<PlanRow, bool>>[]
        {
            row => missing != present,
            row => !(missing == present),
        };
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        await using var connection = await CreatePlanDatabase();

        foreach (var predicate in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id]).Where(predicate).BuildPlan();
            var original = renderer.Render(plan);
            var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

            await Assert.That(query.Sql).IsEqualTo(original.Sql);
            await Assert.That(await ReadIds(connection, original)).IsEqualTo(string.Empty);
            await Assert.That(await ReadIds(connection, query)).IsEqualTo(string.Empty);
        }
    }

    /// <summary>Leaves provider-dependent parameter comparisons to the database.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizePreservesProviderDependentConstantComparisons()
    {
        var first = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        var second = first.ToOffset(TimeSpan.FromHours(2));
        var lower = 9007199254740992m;
        var upper = 9007199254740993m;
        var integer = 1;
        var widerInteger = 1L;
        var name = "Ada";
        var otherName = "ada";
        var cases = new (Expression<Func<PlanRow, bool>> Predicate, string Expected)[]
        {
            (row => first == second, string.Empty),
            (row => first != second, "1,2,3"),
            (row => first >= second, string.Empty),
            (row => lower == upper, "1,2,3"),
            (row => (object)integer == (object)widerInteger, "1,2,3"),
            (row => name == otherName, string.Empty),
        };
        var factory = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = await CreatePlanDatabase();

        foreach (var (predicate, expected) in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).BuildPlan();
            var optimized = new QueryPlanOptimizer().Optimize(plan);

            foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
            {
                var renderer = new SqlQueryRenderer(dialect);
                await Assert.That(renderer.Render(optimized).Sql).IsEqualTo(renderer.Render(plan).Sql);
            }

            var sqliteRenderer = new SqlQueryRenderer(new SqliteDialect());
            await Assert.That(await ReadIds(connection, sqliteRenderer.Render(plan))).IsEqualTo(expected);
            await Assert.That(await ReadIds(connection, sqliteRenderer.Render(optimized))).IsEqualTo(expected);
        }
    }

    /// <summary>Still folds same-type integer comparisons with portable SQL semantics.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeFoldsPortableIntegerComparisons()
    {
        var value = 7;
        var equal = 7;
        var lower = 6;
        var cases = new (Expression<Func<PlanRow, bool>> Predicate, bool Expected)[]
        {
            (row => value == equal, true),
            (row => value != equal, false),
            (row => value > lower, true),
            (row => value < lower, false),
        };
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        await using var connection = await CreatePlanDatabase();

        foreach (var (predicate, expected) in cases)
        {
            var plan = factory.CreateSelect<PlanRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).BuildPlan();
            var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

            await Assert.That(query.Sql).IsEqualTo(
                $"SELECT \"Id\" FROM \"plan_rows\"{(expected ? string.Empty : " WHERE 1 = 0")} ORDER BY \"Id\" ASC");
            await Assert.That(await ReadIds(connection, query)).IsEqualTo(
                await ReadIds(connection, renderer.Render(plan)));
        }
    }

    /// <summary>Leaves multi-value membership filters intact.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeKeepsMultiValueMembership()
    {
        var plan = new SqlQueryBuilder(new PostgreSqlDialect()).CreateSelect()
            .Select("Id").From("plan_rows")
            .Where("Id", WhereOperator.In, new[] { 1, 2 })
            .BuildPlan();
        var query = new SqlQueryRenderer(new PostgreSqlDialect()).Render(new QueryPlanOptimizer().Optimize(plan));

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" WHERE \"Id\" IN (@p0, @p1)");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("1,2");
    }

    /// <summary>Removes repeated membership values without conflating parameter representations.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The nullable int array initializer is inspected for SQL IN values; the expression tree is never compiled.")]
    public async Task OptimizeDeduplicatesMembershipValues()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var plan = factory.CreateSelect().Select("Id").From("plan_rows")
            .Where("Optional", WhereOperator.In, new[] { 1, 1, 2, 2 })
            .OrderBy("Id").BuildPlan();
        var single = factory.CreateSelect<PlanRow>().Select([row => row.Id])
            .Where(row => !new int?[] { 1, 1 }.Contains(row.Optional))
            .OrderBy(row => row.Id).BuildPlan();
        var typed = factory.CreateSelect().Select("Id").From("plan_rows")
            .Where("Id", WhereOperator.In, new object[] { 1, 1, 1L, 1.0m, 1.00m, 0.0, -0.0 })
            .BuildPlan();
        await using var connection = await CreatePlanDatabase();

        var query = renderer.Render(optimizer.Optimize(plan));
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" WHERE \"Optional\" IN (@p0, @p1) ORDER BY \"Id\" ASC");
        await Assert.That(await ReadIds(connection, query)).IsEqualTo("1,2");
        await Assert.That(await ReadIds(connection, renderer.Render(plan))).IsEqualTo("1,2");
        var notIn = renderer.Render(optimizer.Optimize(single));
        await Assert.That(notIn.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" WHERE \"Optional\" <> @p0 ORDER BY \"Id\" ASC");
        await Assert.That(await ReadIds(connection, notIn)).IsEqualTo("2");
        await Assert.That(await ReadIds(connection, renderer.Render(single))).IsEqualTo("2");
        await Assert.That(renderer.Render(optimizer.Optimize(typed)).Parameters.Count).IsEqualTo(6);
    }

    /// <summary>Removes repeated grouping columns while preserving result groups.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeDeduplicatesGroupingColumns()
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect()
            .Select("Id").From("plan_rows").GroupBy("Id", "Id", "Name", "Name").OrderBy("Id").BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));
        await using var connection = await CreatePlanDatabase();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"plan_rows\" GROUP BY \"Id\", \"Name\" ORDER BY \"Id\" ASC");
        await Assert.That(await ReadIds(connection, query)).IsEqualTo(
            await ReadIds(connection, renderer.Render(plan)));
    }

    /// <summary>Optimizes write filters without dropping explicit all-row predicates.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeWritePredicatesPreservesAffectedRowsAndSafety()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var plans = new[]
        {
            factory.CreateUpdate<PlanRow>().Set(row => row.Name, "Changed")
                .Where(row => row.Id == 1 && row.Id == 1).BuildPlan(),
            factory.CreateDelete<PlanRow>().Where(row => row.Id == 1 && row.Id == 1).BuildPlan(),
            factory.CreateUpdate<PlanRow>().Set(row => row.Name, "Changed").Where(row => true).BuildPlan(),
            factory.CreateDelete<PlanRow>().Where(row => true).BuildPlan(),
            factory.CreateUpdate<PlanRow>().Set(row => row.Name, "Changed").Where(row => false).BuildPlan(),
            factory.CreateDelete<PlanRow>().Where(row => false).BuildPlan(),
            factory.CreateUpdate<PlanRow>().Set(row => row.Name, "Changed").AllowAllRows().BuildPlan(),
            factory.CreateDelete<PlanRow>().AllowAllRows().BuildPlan(),
        };
        var expected = new[] { 1, 1, 3, 3, 0, 0, 3, 3 };

        for (var index = 0; index < plans.Length; index++)
        {
            var original = renderer.Render(plans[index]);
            var query = renderer.Render(optimizer.Optimize(plans[index]));
            await using var originalDatabase = await CreatePlanDatabase();
            await using var optimizedDatabase = await CreatePlanDatabase();

            await Assert.That(await ExecuteWrite(originalDatabase, original)).IsEqualTo(expected[index]);
            await Assert.That(await ExecuteWrite(optimizedDatabase, query)).IsEqualTo(expected[index]);
            var read = factory.CreateSelect().Select("Id", "Name").From("plan_rows").OrderBy("Id").Build();
            await Assert.That(await ReadRows(optimizedDatabase, read)).IsEqualTo(
                await ReadRows(originalDatabase, read));
            if (index < 2)
            {
                await Assert.That(query.Parameters.Count).IsEqualTo(index == 0 ? 2 : 1);
            }
            else if (index < 4)
            {
                await Assert.That(query.Sql.EndsWith(" WHERE 1 = 1", StringComparison.Ordinal)).IsTrue();
            }
        }
    }

    /// <summary>Retains JOIN keys, filters, and ordering columns while removing unused joined output.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizePrunesJoinedProjectionAndKeepsReferences()
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect<PlanRow>()
            .Select([row => row.Id])
            .JoinSubquery<JoinedPlanRow, JoinedPlanRow>(
                JoinType.Left,
                subquery => subquery.Select(row => row.Id, row => row.Name, row => row.Filter, row => row.Sort)
                    .Where(row => row.Id, WhereOperator.GreaterThan, 0),
                (row, joined) => row.Optional == joined.Id)
            .Where((JoinedPlanRow joined) => joined.Filter, WhereOperator.Equal, 7)
            .OrderBy((JoinedPlanRow joined) => joined.Sort)
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var original = renderer.Render(plan);
        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"plan_rows\" AS \"t0\" LEFT JOIN (SELECT \"Id\", \"Filter\", \"Sort\" FROM \"joined_rows\" WHERE \"Id\" > @p0) AS \"t1\" ON \"t0\".\"Optional\" = \"t1\".\"Id\" WHERE \"t1\".\"Filter\" = @p1 ORDER BY \"t1\".\"Sort\" ASC");
        await Assert.That(original.Sql.Contains("SELECT \"Id\", \"Name\", \"Filter\", \"Sort\"")).IsTrue();
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("0,7");
        await using var connection = await CreatePlanDatabase();
        await Assert.That(await ReadIds(connection, original)).IsEqualTo("1,2");
        await Assert.That(await ReadIds(connection, query)).IsEqualTo("1,2");
    }

    /// <summary>Keeps derived columns referenced by later joins, GROUP BY, and HAVING.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeRetainsLaterJoinAndGroupingColumns()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var laterJoin = factory.CreateSelect().SelectColumn("Id", "r")
            .SelectColumn("optional", "D").From("plan_rows", "r")
            .JoinSubquery(
                JoinType.Inner,
                subquery => subquery.Select("Id", "Optional", "Name", "Unused").From("plan_rows"),
                "d",
                "Id",
                "Id",
                "r")
            .Join(JoinType.Left, "joined_rows", "j", "Name", "Name", "d")
            .BuildPlan();
        var joined = renderer.Render(optimizer.Optimize(laterJoin));
        await Assert.That(joined.Sql.Contains("(SELECT \"Id\", \"Optional\", \"Name\" FROM \"plan_rows\") AS \"d\"")).IsTrue();

        var grouped = factory.CreateSelect<PlanRow>().Select(AggregateFunction.Count)
            .JoinSubquery<JoinedPlanRow, JoinedPlanRow>(
                JoinType.Left,
                subquery => subquery.Select(row => row.Id, row => row.Name, row => row.Filter, row => row.Sort),
                (row, joinedRow) => row.Optional == joinedRow.Id)
            .GroupBy<JoinedPlanRow>(row => row.Name)
            .Having((JoinedPlanRow row) => row.Name, WhereOperator.Equal, "First")
            .BuildPlan();
        var query = renderer.Render(optimizer.Optimize(grouped));
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT COUNT(*) FROM \"plan_rows\" AS \"t0\" LEFT JOIN (SELECT \"Id\", \"Name\" FROM \"joined_rows\") AS \"t1\" ON \"t0\".\"Optional\" = \"t1\".\"Id\" GROUP BY \"t1\".\"Name\" HAVING \"t1\".\"Name\" = @p0");
        await using var connection = await CreatePlanDatabase();
        await Assert.That(await ReadIds(connection, joined)).IsEqualTo(await ReadIds(connection, renderer.Render(laterJoin)));
        await Assert.That(await ReadIds(connection, query)).IsEqualTo("1");
    }

    /// <summary>Preserves derived output shape when pruning could change results or invalidate aliases.</summary>
    /// <param name="shape">The shape that prevents pruning.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("distinct")]
    [Arguments("ordered")]
    [Arguments("union")]
    [Arguments("wildcard")]
    public async Task OptimizeKeepsSensitiveJoinedProjections(string shape)
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect()
            .SelectColumn(shape == "wildcard" ? "*" : "Id", "d")
            .From("plan_rows", "r")
            .JoinSubquery(
                JoinType.Cross,
                subquery =>
                {
                    subquery.SelectColumn("Id", "s", "Id")
                        .SelectColumn("Name", "s", "Label").From("plan_rows", "s");
                    switch (shape)
                    {
                        case "distinct":
                            subquery.Distinct();
                            break;
                        case "ordered":
                            subquery.OrderBy("Label").Limit(1);
                            break;
                        case "union":
                            subquery.UnionAll(branch => branch.Select("Id", "Name").From("plan_rows"));
                            break;
                    }
                },
                "d")
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var original = renderer.Render(plan);
        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

        await Assert.That(query.Sql).IsEqualTo(original.Sql);
        await using var connection = await CreatePlanDatabase();
        await Assert.That(await ReadIds(connection, query)).IsEqualTo(await ReadIds(connection, original));
    }

    /// <summary>Tracks outer columns referenced only by scalar, membership, and EXISTS subqueries.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeRetainsDerivedColumnsUsedBySubqueries()
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect<PlanRow>()
            .FromSubquery<PlanRow>(subquery => subquery.Select(
                row => row.Id, row => row.Name, row => row.Optional, row => row.Unused))
            .Select([row => row.Id])
            .SelectSubquery<JoinedPlanRow>(
                subquery => subquery.Select(AggregateFunction.Count),
                "Matches",
                (row, joined) => row.Optional == joined.Id)
            .WhereInSubquery<PlanRow>(row => row.Name, subquery => subquery.Select([row => row.Name]))
            .WhereExists<JoinedPlanRow>(
                subquery => subquery.Where(joined => joined.Filter, WhereOperator.Equal, 7),
                (row, joined) => row.Optional == joined.Id)
            .OrderBy(row => row.Id)
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var original = renderer.Render(plan);
        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

        await Assert.That(query.Sql.Contains("FROM (SELECT \"Id\", \"Name\", \"Optional\" FROM \"plan_rows\")")).IsTrue();
        await using var connection = await CreatePlanDatabase();
        await Assert.That(await ReadIds(connection, original)).IsEqualTo("1,2");
        await Assert.That(await ReadIds(connection, query)).IsEqualTo("1,2");
    }

    /// <summary>Retains outer derived columns referenced inside nested FROM and JOIN sources.</summary>
    /// <param name="index">The nested source shape.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task OptimizeRetainsCorrelationsInsideNestedDerivedSources(int index)
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var optimizer = new QueryPlanOptimizer();
        var plans = new[]
        {
            factory.CreateSelect().Select("Id")
                .FromSubquery(inner => inner.Select("Id", "Name", "Unused").From("plan_rows"), "d")
                .WhereExists(sub => sub
                    .FromSubquery(inner => inner.SelectColumn("Name", "d", "n").From("plan_rows", "i"), "x")
                    .Where("n", WhereOperator.Equal, "Ada"))
                .OrderBy("Id").BuildPlan(),
            factory.CreateSelect().SelectColumn("Id", "d").From("plan_rows", "r")
                .JoinSubquery(JoinType.Cross, inner => inner.Select("Id", "Name", "Unused").From("plan_rows"), "d")
                .Where("Id", WhereOperator.Equal, 1)
                .WhereExists(sub => sub.SelectColumn("n", "x").From("plan_rows", "s")
                    .JoinSubquery(
                        JoinType.Cross,
                        inner => inner.SelectColumn("Name", "d", "n").From("plan_rows", "i"),
                        "x"))
                .OrderBy("Id").BuildPlan(),
        };
        var expected = new[] { "1", "1,2,3" };
        await using var connection = await CreatePlanDatabase();

        var original = renderer.Render(plans[index]);
        var query = renderer.Render(optimizer.Optimize(plans[index]));
        var originalIds = (await ReadIds(connection, original)).Split(',').OrderBy(id => id, StringComparer.Ordinal);
        var optimizedIds = (await ReadIds(connection, query)).Split(',').OrderBy(id => id, StringComparer.Ordinal);

        await Assert.That(query.Sql.Contains("(SELECT \"Id\", \"Name\" FROM \"plan_rows\") AS \"d\"")).IsTrue();
        await Assert.That(string.Join(",", originalIds)).IsEqualTo(expected[index]);
        await Assert.That(string.Join(",", optimizedIds)).IsEqualTo(expected[index]);
    }

    /// <summary>Preserves all derived columns for a nested correlated wildcard.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizeRetainsColumnsForNestedCorrelatedWildcard()
    {
        var plan = new SqlQueryBuilder(new PostgreSqlDialect()).CreateSelect()
            .Select("Id")
            .FromSubquery(inner => inner.Select("Id", "Name", "Unused").From("plan_rows"), "d")
            .WhereExists(sub => sub.SelectColumn("*", "d").From("plan_rows", "i"))
            .BuildPlan();
        var renderer = new SqlQueryRenderer(new PostgreSqlDialect());
        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));

        await Assert.That(query.Sql).IsEqualTo(renderer.Render(plan).Sql);
    }

    /// <summary>Still prunes outer columns when a nested wildcard refers to a different source.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptimizePrunesOuterColumnsWithUnrelatedNestedWildcard()
    {
        var plan = new SqlQueryBuilder(new SqliteDialect()).CreateSelect()
            .Select("Id")
            .FromSubquery(inner => inner.Select("Id", "Name", "Unused").From("plan_rows"), "d")
            .WhereExists(sub => sub.SelectColumn("*", "i").From("plan_rows", "i")
                .WhereColumns("Name", WhereOperator.Equal, "Name", "i", "d"))
            .OrderBy("Id").BuildPlan();
        var renderer = new SqlQueryRenderer(new SqliteDialect());
        var original = renderer.Render(plan);
        var query = renderer.Render(new QueryPlanOptimizer().Optimize(plan));
        await using var connection = await CreatePlanDatabase();

        await Assert.That(query.Sql.Contains("(SELECT \"Id\", \"Name\" FROM \"plan_rows\") AS \"d\"")).IsTrue();
        await Assert.That(await ReadIds(connection, original)).IsEqualTo("1,2,3");
        await Assert.That(await ReadIds(connection, query)).IsEqualTo("1,2,3");
    }

    /// <summary>Checks the pipeline composes plan creation, optimization, and rendering.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PipelineBuildsFromCompletedBuilder()
    {
        var pipeline = new SqlQueryPipeline(new SqliteDialect())
            .SetOptimizers(new QueryPlanOptimizer());
        var query = pipeline.Build(builder =>
            builder.CreateSelect()
                .Select("Id")
                .From("Rows")
                .Limit(10)
                .Offset(0));

        await Assert.That(query.Sql).IsEqualTo("SELECT \"Id\" FROM \"Rows\" LIMIT @p0");
    }

    /// <summary>Checks dialect-specific SELECT capabilities are validated during rendering.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PipelineDefersDialectValidationUntilRender()
    {
        var pipeline = new SqlQueryPipeline(new MySqlDialect());

        await Assert.That(() => pipeline.Build(builder =>
            builder.CreateSelect()
                .Select("Id")
                .From("Rows")
                .Join(JoinType.Full, "Other", "o", "OtherId", "Id")))
            .Throws<NotSupportedException>();
    }

    /// <summary>Checks incompatible conflict semantics cannot render as invalid SQL.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PipelineRejectsIncompatibleConflictPlan()
    {
        var pipeline = new SqlQueryPipeline(new MySqlDialect());

        await Assert.That(() => pipeline.Build(builder =>
            builder.CreateInsert()
                .Into("Rows")
                .Value("Id", 1)
                .OnConflict("Id")
                .DoUpdate()
                .SetFromInserted("Id")))
            .Throws<NotSupportedException>();
    }

    private static async Task<SqliteConnection> CreatePlanDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var setup = connection.CreateCommand();
        setup.CommandText = """
            CREATE TABLE plan_rows (Id INTEGER, Name TEXT, Optional INTEGER, Unused INTEGER, Real REAL);
            INSERT INTO plan_rows VALUES (1, 'Ada', 1, 10, 1.5), (2, 'Grace', 2, 20, 2.5), (3, 'Null', NULL, 30, 3.5);
            CREATE TABLE joined_rows (Id INTEGER, Name TEXT, Filter INTEGER, Sort INTEGER);
            INSERT INTO joined_rows VALUES (1, 'First', 7, 1), (2, 'Second', 7, 2);
            """;
        await setup.ExecuteNonQueryAsync();
        return connection;
    }

    private static async Task<string> ReadIds(SqliteConnection connection, IBuiltQuery query)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = query.Sql;
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetInt32(0));
        }

        return string.Join(",", ids);
    }

    private static async Task<int> ExecuteWrite(SqliteConnection connection, IBuiltQuery query)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = query.Sql;
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ReadRows(SqliteConnection connection, IBuiltQuery query)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = query.Sql;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add($"{reader.GetInt32(0)}:{reader.GetString(1)}");
        }

        return string.Join(",", rows);
    }

    [System.ComponentModel.DataAnnotations.Schema.Table("plan_rows")]
    private sealed class PlanRow
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int? Optional { get; set; }

        public int Unused { get; set; }

        public double Real { get; set; }
    }

    [System.ComponentModel.DataAnnotations.Schema.Table("joined_rows")]
    private sealed class JoinedPlanRow
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Filter { get; set; }

        public int Sort { get; set; }
    }
}
