using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

namespace Core.Tests;

public sealed class QueryFactoryTests
{
    [Test]
    public async Task InMemoryCacheRejectsNullFactoriesAndIncompatibleKeyTypes()
    {
        var cache = new InMemoryQueryCache();
        await Assert.That(() => cache.GetOrAdd<object>("null", () => null!)).Throws<InvalidOperationException>();
        await Assert.That(() => cache.GetOrAdd<object>("null", () => new object())).Throws<InvalidOperationException>();
        var cached = cache.GetOrAdd("key", () => "first");
        await Assert.That(cached).IsEqualTo("first");
        await Assert.That(() => cache.GetOrAdd("key", () => new System.Text.StringBuilder())).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task NoCacheInvokesFactoryOnEveryCallAndWorksWithQueries()
    {
        var cache = new NoCacheQueryCache();
        var calls = 0;
        var first = cache.GetOrAdd("key", () => new object());
        var second = cache.GetOrAdd("key", () => { calls++; return new object(); });
        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        await Assert.That(calls).IsEqualTo(1);

        var factory = new SelectQueryBuilder(new SqliteDialect(), cache);
        var sql = factory.CreateSelect<CachedRow>().Select([row => row.Name]).Build().Sql;
        await Assert.That(sql).IsEqualTo("SELECT \"display_name\" FROM \"cache_rows\"");
        await Assert.That(factory.CreateSelect<CachedRow>().Select([row => row.Name]).Build().Sql).IsEqualTo(sql);
    }

    [Test]
    public async Task NoCacheRejectsInvalidInputsAndPropagatesFactoryErrors()
    {
        var cache = new NoCacheQueryCache();
        await Assert.That(() => cache.GetOrAdd<object>(null!, () => new object())).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd<object>("key", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd<object>("key", () => null!)).Throws<InvalidOperationException>();
        await Assert.That(() => cache.GetOrAdd<object>("key", () => throw new ArgumentException("Factory failed.")))
            .Throws<ArgumentException>().WithMessage("Factory failed.");
    }

    [Test]
    public async Task SharedCacheKeepsModelsAndQueryValuesSeparate()
    {
        var cache = new CountingCache();
        var sqlite = new SelectQueryBuilder(new SqliteDialect(), cache);
        var postgres = new SelectQueryBuilder(new PostgreSqlDialect(), cache);
        var first = sqlite.CreateSelect<CachedRow>().Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, "First").Build();
        var other = sqlite.CreateSelect<OtherRow>().Select([row => row.Name]).Build();
        var initialized = cache.Initializations;
        var second = postgres.CreateSelect<CachedRow>().Select([row => row.Name])
            .Where(row => row.Name, WhereOperator.Equal, "Second").Build();
        await Assert.That(initialized > 0).IsTrue();
        await Assert.That(cache.Initializations).IsEqualTo(initialized);
        await Assert.That(first.Sql).IsEqualTo(
            "SELECT \"display_name\" FROM \"cache_rows\" WHERE \"display_name\" = @p0");
        await Assert.That(other.Sql).IsEqualTo("SELECT \"other_name\" FROM \"other_rows\"");
        await Assert.That(second.Sql).IsEqualTo(first.Sql);
        await Assert.That(first.Parameters[0].Value).IsEqualTo("First");
        await Assert.That(second.Parameters[0].Value).IsEqualTo("Second");
        await Assert.That(first.ToString()).IsEqualTo(
            "SELECT \"display_name\" FROM \"cache_rows\" WHERE \"display_name\" = 'First'");
    }

    [Test]
    public async Task CachedSchemasStayIsolatedFromOverridesAndDialects()
    {
        var cache = new CountingCache();
        var sqlite = new SelectQueryBuilder(new SqliteDialect(), cache);
        var postgres = new SelectQueryBuilder(new PostgreSqlDialect(), cache);
        var original = sqlite.CreateTable<CachedRow>().Build();
        var initialized = cache.Initializations;
        var bytes = new byte[] { 3, 4 };
        var changed = sqlite.CreateTable<CachedRow>()
            .Column(row => row.Name, ColumnType.Text, length: 20)
            .Default(row => row.Name, "Changed").Default(row => row.Data, bytes)
            .PrimaryKey(row => row.Name);
        bytes[0] = 9;
        var modified = changed.Build();
        var unchanged = postgres.CreateTable<CachedRow>().Build();
        await Assert.That(initialized > 0).IsTrue();
        await Assert.That(cache.Initializations).IsEqualTo(initialized);
        await Assert.That(modified.Sql.Contains("DEFAULT ('Changed')")).IsTrue();
        await Assert.That(modified.Sql.Contains("DEFAULT (X'0304')")).IsTrue();
        await Assert.That(modified.Sql.Contains("PRIMARY KEY (\"display_name\")")).IsTrue();
        await Assert.That(unchanged.Sql.Contains("\"display_name\" VARCHAR(100) NOT NULL DEFAULT ('Original')")).IsTrue();
        await Assert.That(unchanged.Sql.Contains("DEFAULT (decode('0102', 'hex'))")).IsTrue();
        await Assert.That(unchanged.Sql.Contains("PRIMARY KEY (\"row_id\")")).IsTrue();
        await Assert.That(sqlite.CreateTable<CachedRow>().Build().Sql).IsEqualTo(original.Sql);
    }

    [Test]
    public async Task ConcurrentQueriesInitializeModelMetadataOnce()
    {
        var cache = new CountingCache();
        var factory = new SelectQueryBuilder(new SqliteDialect(), cache);
        var queries = await Task.WhenAll(Enumerable.Range(0, 64).Select(id => Task.Run(() =>
            factory.CreateSelect<CachedRow>().Select([row => row.Id])
                .Where(row => row.Id, WhereOperator.Equal, id).Build())));
        await Assert.That(cache.Initializations).IsEqualTo(1);
        for (var index = 0; index < queries.Length; index++)
        {
            await Assert.That(queries[index].Parameters.Count).IsEqualTo(1);
            await Assert.That(queries[index].Parameters[0].Value).IsEqualTo(index);
        }
    }

    [Test]
    public async Task WarmMetadataStillRejectsInvalidSelectorsAndPreservesExceptionTypes()
    {
        var cache = new CountingCache();
        var factory = new SelectQueryBuilder(new SqliteDialect(), cache);
        factory.CreateSelect<CachedRow>().Select([row => row.Id]).Build();
        await Assert.That(() => factory.CreateSelect<CachedRow>().Select(row => row.Id + 1)).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<CachedRow>().Select([row => row.Ignored])).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<CachedRow>().Select([row => row.Ignored])).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<SchemaRow>()).Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateSelect<SchemaRow>()).Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateTable<UnsupportedRow>()).Throws<NotSupportedException>();
        await Assert.That(() => factory.CreateTable<UnsupportedRow>()).Throws<NotSupportedException>();
    }

    [Test]
    public async Task EveryBuilderPropagatesBuildFailures()
    {
        var factory = new SelectQueryBuilder(new SqliteDialect(), new InMemoryQueryCache());
        Func<IBuiltQuery>[] failures =
        [
            () => factory.CreateSelect().Build(),
            () => factory.CreateSelect<CachedRow>().Build(),
            () => ((IInsertReturningQueryBuilder)factory.CreateInsert().Into("Rows")).Build(),
            () => ((IInsertReturningQueryBuilder<CachedRow>)factory.CreateInsert<CachedRow>()).Build(),
            () => ((IUpdateReadyQueryBuilder)factory.CreateUpdate().Table("Rows").Set("Name", "private-value")).Build(),
            () => ((IUpdateReadyQueryBuilder<CachedRow>)factory.CreateUpdate<CachedRow>().Set(row => row.Name, "private-value")).Build(),
            () => ((IDeleteReadyQueryBuilder)factory.CreateDelete().From("Rows")).Build(),
            () => ((IDeleteReadyQueryBuilder<CachedRow>)factory.CreateDelete<CachedRow>()).Build(),
            () => ((ICreateTableReadyQueryBuilder)factory.CreateTable().Table("Rows")).Build(),
            () => factory.CreateTable<CachedRow>().AutoIncrement(row => row.Name).Build()
        ];
        foreach (var build in failures)
        {
            await Assert.That(build).Throws<InvalidOperationException>();
        }
    }

    [Test]
    public async Task RendererExceptionsArePropagatedUnchanged()
    {
        var dialect = new FailingLiteralDialect();
        var factory = new SelectQueryBuilder(dialect, new InMemoryQueryCache());
        var builder = factory.CreateTable().Table("Rows").Column("Name", ColumnType.Text)
            .Default("Name", "secret-default");
        NotSupportedException? caught = null;
        try
        {
            builder.Build();
        }
        catch (NotSupportedException error)
        {
            caught = error;
        }

        await Assert.That(ReferenceEquals(caught, dialect.Failure)).IsTrue();
    }

    private sealed class CountingCache : IQueryCache
    {
        private readonly InMemoryQueryCache _inner = new();
        private int _initializations;
        internal int Initializations => Volatile.Read(ref _initializations);

        public T GetOrAdd<T>(object key, Func<T> valueFactory) where T : class
        {
            return _inner.GetOrAdd(key, () =>
            {
                Interlocked.Increment(ref _initializations);
                return valueFactory();
            });
        }
    }

    private sealed class FailingLiteralDialect : ISqlDialect
    {
        private readonly SqliteDialect _sqlite = new();
        internal NotSupportedException Failure { get; } = new("secret-default");
        public string QuoteIdentifier(string identifier)
        {
            return _sqlite.QuoteIdentifier(identifier);
        }

        public string GetParameterName(int index)
        {
            return _sqlite.GetParameterName(index);
        }

        public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
        {
            return _sqlite.GetColumnType(type, length, precision, scale);
        }

        public string FormatLiteral(object? value)
        {
            throw Failure;
        }

        public string AutoIncrementClause => _sqlite.AutoIncrementClause;

        public bool AutoIncrementIncludesPrimaryKey => _sqlite.AutoIncrementIncludesPrimaryKey;
    }

    [Table("cache_rows")]
    private sealed class CachedRow
    {
        [Key, Column("row_id")]
        public int Id { get; set; }
        [Required, StringLength(100), Column("display_name"), DefaultValue("Original")]
        public string Name { get; set; } = "";
        [DefaultValue(new byte[] { 1, 2 })]
        public byte[]? Data { get; set; }
        [NotMapped]
        public object? Ignored { get; set; }
    }

    [Table("other_rows")]
    private sealed class OtherRow
    {
        [Column("other_name")]
        public string Name { get; set; } = "";
    }

    [Table("Rows", Schema = "unsupported")]
    private sealed class SchemaRow
    {
        public int Id { get; set; }
    }

    private sealed class UnsupportedRow
    {
        public object? Value { get; set; }
    }
}
