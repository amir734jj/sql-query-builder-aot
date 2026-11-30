// This file is part of SqlQueryBuilderAot.

namespace Benchmark;

using System.ComponentModel.DataAnnotations.Schema;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Dapper;
using Microsoft.EntityFrameworkCore;
using SqlKata;
using SqlKata.Compilers;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Output;

/// <summary>Compares equivalent SQLite query-generation workloads.</summary>
[MemoryDiagnoser]
[CategoriesColumn]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class LibraryComparisonBenchmarks
{
    private readonly SqliteCompiler compiler = new();

    private SqlQueryBuilder uncached = null!;

    private SqlQueryBuilder cached = null!;

    private ComparisonContext context = null!;

    private int nextValue;

    /// <summary>Creates reusable factories and warms cached query shapes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        this.uncached = new SqlQueryBuilder(new SqliteDialect(), new NoCacheQueryCache(), new DictionaryMetadataCache());
        this.cached = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
        this.context = new ComparisonContext();
        this.BuilderCachedSimple();
        this.BuilderCachedCorrelated();
        this.EfCoreSimple();
        this.EfCoreCorrelated();
        this.nextValue = 0;
    }

    /// <summary>Disposes the EF Core context.</summary>
    [GlobalCleanup]
    public void Cleanup() => this.context.Dispose();

    /// <summary>Builds a simple query without SQL caching.</summary>
    /// <returns>The query and parameters.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Simple")]
    public IBuiltQuery BuilderUncachedSimple() => BuildSimple(this.uncached, this.NextValue());

    /// <summary>Builds a simple query with an in-memory cache hit.</summary>
    /// <returns>The query and parameters.</returns>
    [Benchmark]
    [BenchmarkCategory("Simple")]
    public IBuiltQuery BuilderCachedSimple() => BuildSimple(this.cached, this.NextValue());

    /// <summary>Compiles a simple SqlKata query.</summary>
    /// <returns>The SQL and bindings.</returns>
    [Benchmark]
    [BenchmarkCategory("Simple")]
    public SqlResult SqlKataSimple() => this.compiler.Compile(
        new Query("Users").Select("Id", "Name").Where("Id", ">", this.NextValue()));

    /// <summary>Resolves a simple Dapper.SqlBuilder template.</summary>
    /// <returns>The resolved template.</returns>
    [Benchmark]
    [BenchmarkCategory("Simple")]
    public SqlBuilder.Template DapperSimple()
    {
        var builder = new SqlBuilder();
        var template = builder.AddTemplate("SELECT \"Id\", \"Name\" FROM \"Users\" /**where**/");
        builder.Where("\"Id\" > @id", new { id = this.NextValue() });
        _ = template.RawSql;
        return template;
    }

    /// <summary>Creates an EF Core command for a simple query.</summary>
    /// <returns>The SQL command text.</returns>
    [Benchmark]
    [BenchmarkCategory("Simple")]
    public string EfCoreSimple()
    {
        var id = this.NextValue();
        using var command = this.context.Set<User>()
            .Where(user => user.Id > id)
            .Select(user => new { user.Id, user.Name })
            .CreateDbCommand();
        return command.CommandText;
    }

    /// <summary>Builds a correlated query without SQL caching.</summary>
    /// <returns>The query and parameters.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Correlated")]
    public IBuiltQuery BuilderUncachedCorrelated() => BuildCorrelated(this.uncached, this.NextValue());

    /// <summary>Builds a correlated query with an in-memory cache hit.</summary>
    /// <returns>The query and parameters.</returns>
    [Benchmark]
    [BenchmarkCategory("Correlated")]
    public IBuiltQuery BuilderCachedCorrelated() => BuildCorrelated(this.cached, this.NextValue());

    /// <summary>Compiles a correlated SqlKata query.</summary>
    /// <returns>The SQL and bindings.</returns>
    [Benchmark]
    [BenchmarkCategory("Correlated")]
    public SqlResult SqlKataCorrelated() => this.compiler.Compile(
        new Query("Users as u")
            .Select("u.Id", "u.Name")
            .Where("u.Id", ">", this.NextValue())
            .WhereExists(sub => sub.From("Departments as d")
                .WhereColumns("d.Id", "=", "u.DepartmentId")
                .Where("d.Name", "Engineering"))
            .OrderBy("u.Id"));

    /// <summary>Resolves a correlated Dapper.SqlBuilder template.</summary>
    /// <returns>The resolved template.</returns>
    [Benchmark]
    [BenchmarkCategory("Correlated")]
    public SqlBuilder.Template DapperCorrelated()
    {
        var builder = new SqlBuilder();
        var template = builder.AddTemplate("SELECT \"u\".\"Id\", \"u\".\"Name\" FROM \"Users\" AS \"u\" /**where**/ ORDER BY \"u\".\"Id\"");
        builder.Where("\"u\".\"Id\" > @id", new { id = this.NextValue() });
        builder.Where("EXISTS (SELECT 1 FROM \"Departments\" AS \"d\" WHERE \"d\".\"Id\" = \"u\".\"DepartmentId\" AND \"d\".\"Name\" = @name)", new { name = "Engineering" });
        _ = template.RawSql;
        return template;
    }

    /// <summary>Creates an EF Core command for a correlated query.</summary>
    /// <returns>The SQL command text.</returns>
    [Benchmark]
    [BenchmarkCategory("Correlated")]
    public string EfCoreCorrelated()
    {
        var id = this.NextValue();
        var name = "Engineering";
        using var command = this.context.Set<User>()
            .Where(user => user.Id > id)
            .Where(user => this.context.Set<Department>()
                .Any(department => department.Id == user.DepartmentId && department.Name == name))
            .OrderBy(user => user.Id)
            .Select(user => new { user.Id, user.Name })
            .CreateDbCommand();
        return command.CommandText;
    }

    private static IBuiltQuery BuildSimple(SqlQueryBuilder factory, int id) => factory.CreateSelect<User>()
        .Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.GreaterThan, id)
        .Build();

    private static IBuiltQuery BuildCorrelated(SqlQueryBuilder factory, int id) => factory.CreateSelect<User>()
        .Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.GreaterThan, id)
        .WhereExists<Department>(
            subquery => subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
            (user, department) => user.DepartmentId == department.Id)
        .OrderBy(user => user.Id)
        .Build();

    private int NextValue() => unchecked(this.nextValue++);

    private sealed class ComparisonContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseSqlite("Data Source=:memory:");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>();
            modelBuilder.Entity<Department>();
        }
    }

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
