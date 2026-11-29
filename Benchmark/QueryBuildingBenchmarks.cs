// This file is part of SqlQueryBuilderAot.

namespace Benchmark;

using System.ComponentModel.DataAnnotations.Schema;
using BenchmarkDotNet.Attributes;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

/// <summary>SQL caching options used by the benchmarks.</summary>
public enum CacheStrategy
{
    /// <summary>Do not cache SQL.</summary>
    None,

    /// <summary>Evict the least recently used SQL.</summary>
    Lru,

    /// <summary>Evict the earliest inserted SQL.</summary>
    Fifo,

    /// <summary>Keep SQL without a size limit.</summary>
    Unbounded,
}

/// <summary>Compares SQL query building across cache strategies.</summary>
[MemoryDiagnoser]
public class QueryBuildingBenchmarks
{
    private static readonly string[] Columns = Enumerable.Range(0, 11)
        .Select(index => $"Column{index}")
        .ToArray();

    private static readonly int[][] InValues =
    [
        Enumerable.Range(1, 1).ToArray(),
        Enumerable.Range(1, 16).ToArray(),
        Enumerable.Range(1, 256).ToArray(),
    ];

    private SelectQueryBuilder queries = null!;

    private int nextValue;

    private int nextColumn;

    private int nextColdColumn;

    private bool useHotColumn = true;

    /// <summary>Gets or sets the SQL cache strategy.</summary>
    [Params(CacheStrategy.None, CacheStrategy.Lru, CacheStrategy.Fifo, CacheStrategy.Unbounded)]
    public CacheStrategy Strategy { get; set; }

    /// <summary>Creates a factory and warms the repeated query shapes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        IQueryCache cache = this.Strategy switch
        {
            CacheStrategy.None => new NoCacheQueryCache(),
            CacheStrategy.Lru => new LruQueryCache(10),
            CacheStrategy.Fifo => new FifoQueryCache(10),
            CacheStrategy.Unbounded => new InMemoryQueryCache(),
            _ => throw new ArgumentOutOfRangeException(nameof(this.Strategy)),
        };
        this.queries = new SelectQueryBuilder(new SqliteDialect(), cache);
        this.SimpleSelect();
        this.CorrelatedSelect();
        foreach (var values in InValues)
        {
            this.InSelect(values.Length);
        }

        this.UpdateReturning();
        this.DeleteReturning();
        this.nextValue = 0;
        this.nextColumn = 0;
        this.nextColdColumn = 0;
        this.useHotColumn = true;
    }

    /// <summary>Builds a repeated, parameterized SELECT.</summary>
    /// <returns>The built query.</returns>
    [Benchmark]
    public IBuiltQuery SimpleSelect()
    {
        return this.queries.CreateSelect<User>()
            .Select(user => user.Id, user => user.Name)
            .Where(user => user.Id, WhereOperator.GreaterThan, this.NextValue())
            .Build();
    }

    /// <summary>Builds a repeated SELECT with a correlated subquery.</summary>
    /// <returns>The built query.</returns>
    [Benchmark]
    public IBuiltQuery CorrelatedSelect()
    {
        return this.queries.CreateSelect<User>()
            .Select(user => user.Id, user => user.Name)
            .Where(user => user.Id, WhereOperator.GreaterThan, this.NextValue())
            .WhereExists<Department>(
                subquery => subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                (user, department) => user.DepartmentId == department.Id)
            .OrderBy(user => user.Id)
            .Build();
    }

    /// <summary>Builds an IN query with a preallocated input list to measure parameter-count scaling.</summary>
    /// <param name="count">The number of values in the IN list.</param>
    /// <returns>The built query.</returns>
    [Benchmark]
    [Arguments(1)]
    [Arguments(16)]
    [Arguments(256)]
    public IBuiltQuery InSelect(int count)
    {
        var values = count switch
        {
            1 => InValues[0],
            16 => InValues[1],
            256 => InValues[2],
            _ => throw new ArgumentOutOfRangeException(nameof(count)),
        };
        return this.queries.CreateSelect<User>()
            .Select(user => user.Id, user => user.Name)
            .Where(user => user.Id, WhereOperator.In, values)
            .Build();
    }

    /// <summary>Builds a filtered UPDATE with returned columns and changing parameters.</summary>
    /// <returns>The built query.</returns>
    [Benchmark]
    public IBuiltQuery UpdateReturning() => this.queries.CreateUpdate<User>()
        .Set(user => user.Name, "Changed")
        .Where(user => user.Id, WhereOperator.Equal, this.NextValue())
        .Returning(user => user.Id, user => user.Name)
        .Build();

    /// <summary>Builds a filtered DELETE with returned columns and changing parameters.</summary>
    /// <returns>The built query.</returns>
    [Benchmark]
    public IBuiltQuery DeleteReturning() => this.queries.CreateDelete<User>()
        .Where(user => user.Id, WhereOperator.Equal, this.NextValue())
        .Returning(user => user.Id, user => user.Name)
        .Build();

    /// <summary>Cycles through more query shapes than a bounded cache can hold.</summary>
    /// <returns>The built query.</returns>
    [Benchmark]
    public IBuiltQuery RotatingShapes()
    {
        var column = Columns[this.nextColumn];
        this.nextColumn = (this.nextColumn + 1) % Columns.Length;
        return this.BuildForColumn(column);
    }

    /// <summary>Alternates a hot query shape with a rotating set of cold shapes.</summary>
    /// <returns>The built query.</returns>
    [Benchmark]
    public IBuiltQuery HotAndColdShapes()
    {
        var column = this.useHotColumn ? Columns[0] : Columns[this.nextColdColumn + 1];
        if (!this.useHotColumn)
        {
            this.nextColdColumn = (this.nextColdColumn + 1) % (Columns.Length - 1);
        }

        this.useHotColumn = !this.useHotColumn;
        return this.BuildForColumn(column);
    }

    private IBuiltQuery BuildForColumn(string column)
    {
        return this.queries.CreateSelect()
            .Select("Id")
            .From("Users")
            .Where(column, WhereOperator.Equal, this.NextValue())
            .Build();
    }

    private int NextValue() => unchecked(this.nextValue++);

    [Table("Users")]
    private sealed class User
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int? DepartmentId { get; set; }
    }

    [Table("Departments")]
    private sealed class Department
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}
