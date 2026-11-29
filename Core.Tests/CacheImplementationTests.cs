// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using Microsoft.Extensions.Caching.Memory;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Interfaces;

/// <summary>Checks all cache implementations and their edge cases.</summary>
public sealed class CacheImplementationTests
{
    /// <summary>Checks dictionary query-cache keys and initialization.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryQueryCacheUsesOrdinalKeysAndInitializesOnce()
    {
        var cache = new DictionaryQueryCache();
        var first = cache.GetOrAdd("shape", () => new CachedQueryPlan("SELECT 1", [], []));
        var same = new string(['s', 'h', 'a', 'p', 'e']);
        var upper = cache.GetOrAdd("SHAPE", () => new CachedQueryPlan("SELECT 2", [], []));

        await Assert.That(ReferenceEquals(cache.GetOrAdd(same, () => new CachedQueryPlan("SELECT 9", [], [])), first)).IsTrue();
        await Assert.That(upper.Sql).IsEqualTo("SELECT 2");
        await Assert.That(() => cache.GetOrAdd(null!, () => first)).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd("key", null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks concurrent query initialization with the dictionary implementation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryQueryCacheInitializesResidentKeyOnce()
    {
        var cache = new DictionaryQueryCache();
        var calls = 0;
        var plans = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
            cache.GetOrAdd("shape", () =>
            {
                Interlocked.Increment(ref calls);
                return new CachedQueryPlan("SELECT 1", [], []);
            }))));

        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(plans.All(plan => ReferenceEquals(plan, plans[0]))).IsTrue();
    }

    /// <summary>Checks dictionary query-cache null and mismatched cached plans.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryQueryCacheRejectsNullPlansAndFactoryErrors()
    {
        var cache = new DictionaryQueryCache();
        await Assert.That(() => cache.GetOrAdd("null", () => null!)).Throws<InvalidOperationException>();
        await Assert.That(() => cache.GetOrAdd("error", () => throw new ArgumentException("factory failed")))
            .Throws<ArgumentException>().WithMessage("factory failed");
    }

    /// <summary>Checks memory query-cache default and injected cache behavior.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MemoryQueryCacheUsesInjectedMemoryCacheAndNoExpirationByDefault()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new MemoryQueryCache(memory);
        var first = cache.GetOrAdd("shape", () => new CachedQueryPlan("SELECT 1", [], []));
        var second = cache.GetOrAdd("shape", () => new CachedQueryPlan("SELECT 2", [], []));

        await Assert.That(ReferenceEquals(first, second)).IsTrue();
        await Assert.That(second.Sql).IsEqualTo("SELECT 1");

        cache.Dispose();
        await Assert.That(memory.TryGetValue("shape", out Lazy<CachedQueryPlan>? _)).IsTrue();
    }

    /// <summary>Checks memory query-cache injected-cache expiration configuration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MemoryQueryCacheAppliesConfiguredSlidingExpiration()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new MemoryQueryCache(
            memory,
            entry => entry.SlidingExpiration = TimeSpan.FromMilliseconds(25));

        var first = cache.GetOrAdd("shape", () => new CachedQueryPlan("SELECT 1", [], []));
        await Assert.That(first.Sql).IsEqualTo("SELECT 1");
        await Task.Delay(40);

        await Assert.That(memory.TryGetValue("shape", out Lazy<CachedQueryPlan>? _)).IsFalse();
        var replacement = cache.GetOrAdd("shape", () => new CachedQueryPlan("SELECT 2", [], []));
        await Assert.That(replacement.Sql).IsEqualTo("SELECT 2");
    }

    /// <summary>Checks memory query-cache size limits and validation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MemoryQueryCacheSupportsSizeLimitAndRejectsInvalidInput()
    {
        var cache = new MemoryQueryCache(
            new MemoryCacheOptions { SizeLimit = 2 },
            entry => entry.Size = 1);
        cache.GetOrAdd("one", () => new CachedQueryPlan("SELECT 1", [], []));
        cache.GetOrAdd("two", () => new CachedQueryPlan("SELECT 2", [], []));
        cache.GetOrAdd("three", () => new CachedQueryPlan("SELECT 3", [], []));

        await Assert.That(() => cache.GetOrAdd(null!, () => new CachedQueryPlan("SELECT 0", [], [])))
            .Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd("key", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd("null", () => null!)).Throws<InvalidOperationException>();
        cache.Dispose();
    }

    /// <summary>Checks memory query-cache concurrent factory initialization.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MemoryQueryCacheInitializesResidentKeyOnce()
    {
        var cache = new MemoryQueryCache();
        var calls = 0;
        var plans = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
            cache.GetOrAdd("shape", () =>
            {
                Interlocked.Increment(ref calls);
                return new CachedQueryPlan("SELECT 1", [], []);
            }))));

        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(plans.All(plan => ReferenceEquals(plan, plans[0]))).IsTrue();
        cache.Dispose();
    }

    /// <summary>Checks dictionary metadata-cache keys and type isolation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryMetadataCacheUsesOrdinalKeysAndChecksTypes()
    {
        var cache = new DictionaryMetadataCache();
        var first = cache.GetOrAdd("metadata", () => new MetadataValue("Ada"));
        var same = new string(['m', 'e', 't', 'a', 'd', 'a', 't', 'a']);
        await Assert.That(ReferenceEquals(cache.GetOrAdd(same, () => new MetadataValue("Grace")), first)).IsTrue();
        cache.GetOrAdd("wrong", () => new MetadataValue("Ada"));
        await Assert.That(() => cache.GetOrAdd("wrong", () => "string")).Throws<InvalidOperationException>();
        await Assert.That(() => cache.GetOrAdd(null!, () => first)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks concurrent metadata initialization and no-cache behavior.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MetadataCachesInitializeAndDisableCachingAsSpecified()
    {
        var dictionary = new DictionaryMetadataCache();
        var calls = 0;
        var values = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
            dictionary.GetOrAdd("metadata", () =>
            {
                Interlocked.Increment(ref calls);
                return new MetadataValue("Ada");
            }))));
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(values.All(value => ReferenceEquals(value, values[0]))).IsTrue();

        var noCache = new NoCacheMetadataCache();
        var noCacheCalls = 0;
        var first = noCache.GetOrAdd("metadata", () =>
        {
            noCacheCalls++;
            return new MetadataValue("Ada");
        });
        var second = noCache.GetOrAdd("metadata", () =>
        {
            noCacheCalls++;
            return new MetadataValue("Grace");
        });
        await Assert.That(noCacheCalls).IsEqualTo(2);
        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        await Assert.That(() => noCache.GetOrAdd("null", () => (MetadataValue)null!)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks no-cache query behavior and cached-plan implicit conversion.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NoCacheQueryCacheCallsFactoryAndCachedPlanConvertsFromString()
    {
        var cache = new NoCacheQueryCache();
        var calls = 0;
        var first = cache.GetOrAdd("one", () =>
        {
            calls++;
            return "SELECT 1";
        });
        var second = cache.GetOrAdd("one", () =>
        {
            calls++;
            return "SELECT 2";
        });

        await Assert.That(calls).IsEqualTo(2);
        await Assert.That(first.Sql).IsEqualTo("SELECT 1");
        await Assert.That(second.Sql).IsEqualTo("SELECT 2");
        await Assert.That(() => cache.GetOrAdd(null!, () => "SELECT 0")).Throws<ArgumentNullException>();
        await Assert.That(() => cache.GetOrAdd("key", null!)).Throws<ArgumentNullException>();

        CachedQueryPlan plan = "SELECT 3";
        await Assert.That(plan.Sql).IsEqualTo("SELECT 3");
        await Assert.That(plan.ParameterNames).IsEmpty();
        await Assert.That(plan.SqlOffsets).IsEmpty();
    }

    private sealed class MetadataValue(string name)
    {
        internal string Name { get; } = name;
    }
}
