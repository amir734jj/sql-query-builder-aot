// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Models;

using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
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

    [System.ComponentModel.DataAnnotations.Schema.Table("plan_rows")]
    private sealed class PlanRow
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}
