// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Plans;

using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Coordinates plan creation, optional optimization, and dialect rendering.</summary>
public sealed class SqlQueryPipeline
{
    private SqlQueryBuilder builder;

    private IQueryCache queryCache = new DictionaryQueryCache();

    /// <summary>Initializes a new instance of the <see cref="SqlQueryPipeline"/> class.</summary>
    /// <param name="dialect">The dialect used for the final rendering stage.</param>
    public SqlQueryPipeline(ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        this.Renderer = new SqlQueryRenderer(dialect);
        this.builder = new SqlQueryBuilder();
    }

    /// <summary>Gets the dialect renderer.</summary>
    public SqlQueryRenderer Renderer { get; }

    /// <summary>Gets the optimizer stages in execution order.</summary>
    public IReadOnlyList<IQueryPlanOptimizer> Optimizers { get; private set; } = [];

    /// <summary>Sets the ordered optimizer stages.</summary>
    /// <param name="optimizers">The dialect-independent optimizers.</param>
    /// <returns>The configured pipeline.</returns>
    public SqlQueryPipeline SetOptimizers(params IQueryPlanOptimizer[] optimizers)
    {
        Guard.NotNull(optimizers);
        if (optimizers.Any(optimizer => optimizer is null))
        {
            throw new ArgumentException("Optimizer stages cannot be null.", nameof(optimizers));
        }

        this.Optimizers = optimizers.ToArray();
        return this;
    }

    /// <summary>Sets the cache used for rendered SQL layouts.</summary>
    /// <param name="cache">The query cache.</param>
    /// <returns>The configured pipeline.</returns>
    public SqlQueryPipeline SetQueryCache(IQueryCache cache)
    {
        Guard.NotNull(cache);
        this.queryCache = cache;
        return this;
    }

    /// <summary>Sets the cache used for model metadata.</summary>
    /// <param name="cache">The metadata cache.</param>
    /// <returns>The configured pipeline.</returns>
    public SqlQueryPipeline SetMetadataCache(IMetadataCache cache)
    {
        Guard.NotNull(cache);
        this.builder = new SqlQueryBuilder(this.queryCache, cache);
        return this;
    }

    /// <summary>Builds a query from a completed fluent builder.</summary>
    /// <param name="builder">The plan-producing builder.</param>
    /// <returns>The rendered query.</returns>
    public IBuiltQuery Build(IQueryPlanBuilder builder)
    {
        Guard.NotNull(builder);
        return this.Build(builder.BuildPlan());
    }

    /// <summary>Configures a query using the pipeline's dialect-neutral builder factory.</summary>
    /// <param name="configure">Creates and configures a completed fluent builder.</param>
    /// <returns>The rendered query.</returns>
    public IBuiltQuery Build(Func<SqlQueryBuilder, IQueryPlanBuilder> configure)
    {
        Guard.NotNull(configure);
        var configured = configure(this.builder)
            ?? throw new InvalidOperationException("The pipeline query configuration returned null.");
        return this.Build(configured);
    }

    /// <summary>Optionally optimizes and renders an existing immutable plan.</summary>
    /// <param name="plan">The plan to process.</param>
    /// <returns>The rendered query.</returns>
    public IBuiltQuery Build(QueryPlan plan)
    {
        Guard.NotNull(plan);
        var processed = plan;
        foreach (var optimizer in this.Optimizers)
        {
            processed = optimizer.Optimize(processed);
        }

        return new CachedQueryRenderer(this.queryCache, this.Renderer).Render(processed);
    }
}
