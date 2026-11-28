// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Interfaces;

/// <summary>Gets or sets the BoundedQueryCacheTests value.</summary>
public sealed class BoundedQueryCacheTests
{
    /// <summary>Gets or sets the NewValue value.</summary>
    /// <returns>The operation result.</returns>
    public static string NewValue() => new(['v', 'a', 'l', 'u', 'e']);

    /// <summary>Gets or sets the KeysUseOrdinalStringEquality value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task KeysUseOrdinalStringEquality()
    {
        IQueryCache[] caches = [new LruQueryCache(), new FifoQueryCache()];
        foreach (var cache in caches)
        {
            var value = cache.GetOrAdd("key", () => NewValue());
            var sameKey = new string(['k', 'e', 'y']);
            await Assert.That(ReferenceEquals(cache.GetOrAdd(sameKey, () => NewValue()), value)).IsTrue();
            await Assert.That(ReferenceEquals(cache.GetOrAdd("KEY", () => NewValue()), value)).IsFalse();
            await Assert.That(() => cache.GetOrAdd(null!, () => NewValue())).Throws<ArgumentNullException>();
        }
    }

    /// <summary>Gets or sets the StrategiesEvictByAccessOrInsertionOrder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StrategiesEvictByAccessOrInsertionOrder()
    {
        IQueryCache[] caches = [new LruQueryCache(2), new FifoQueryCache(2)];
        foreach (var cache in caches)
        {
            var first = cache.GetOrAdd("first", () => NewValue());
            var second = cache.GetOrAdd("second", () => NewValue());
            cache.GetOrAdd("first", () => NewValue());
            cache.GetOrAdd("third", () => NewValue());

            var expectedRetained = cache is LruQueryCache ? first : second;
            var retainedKey = cache is LruQueryCache ? "first" : "second";
            var evictedKey = cache is LruQueryCache ? "second" : "first";
            var expectedEvicted = cache is LruQueryCache ? second : first;
            await Assert.That(ReferenceEquals(cache.GetOrAdd(retainedKey, () => NewValue()), expectedRetained)).IsTrue();
            await Assert.That(ReferenceEquals(cache.GetOrAdd(evictedKey, () => NewValue()), expectedEvicted)).IsFalse();
        }
    }

    /// <summary>Gets or sets the DerivedStrategyCanSelectEvictionAndObserveChanges value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task DerivedStrategyCanSelectEvictionAndObserveChanges()
    {
        var cache = new MostRecentlyUsedCache();
        var first = cache.GetOrAdd("first", () => NewValue());
        var second = cache.GetOrAdd("second", () => NewValue());
        cache.GetOrAdd("first", () => NewValue());
        cache.GetOrAdd("third", () => NewValue());

        await Assert.That(string.Join(",", cache.Events)).IsEqualTo(
            "added:first,added:second,accessed:first,evicted:first,added:third");
        await Assert.That(ReferenceEquals(cache.GetOrAdd("second", () => NewValue()), second)).IsTrue();
        await Assert.That(ReferenceEquals(cache.GetOrAdd("first", () => NewValue()), first)).IsFalse();
    }

    /// <summary>Gets or sets the InvalidEvictionSelectionDoesNotRemoveEntries value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidEvictionSelectionDoesNotRemoveEntries()
    {
        var cache = new InvalidStrategyCache();
        var value = cache.GetOrAdd("first", () => NewValue());
        await Assert.That(() => cache.GetOrAdd("second", () => NewValue())).Throws<InvalidOperationException>();
        await Assert.That(ReferenceEquals(cache.GetOrAdd("first", () => NewValue()), value)).IsTrue();
    }

    /// <summary>Gets or sets the DefaultCapacityIsTen value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task DefaultCapacityIsTen()
    {
        IQueryCache[] caches = [new LruQueryCache(), new FifoQueryCache()];
        foreach (var cache in caches)
        {
            var first = cache.GetOrAdd("0", () => NewValue());
            for (var key = 1; key < 10; key++)
            {
                cache.GetOrAdd(key.ToString(System.Globalization.CultureInfo.InvariantCulture), () => NewValue());
            }

            await Assert.That(ReferenceEquals(cache.GetOrAdd("0", () => NewValue()), first)).IsTrue();
            cache.GetOrAdd("10", () => NewValue());
            var evictedKey = cache is LruQueryCache ? "1" : "0";
            var calls = 0;
            cache.GetOrAdd(evictedKey, () =>
            {
                calls++;
                return NewValue();
            });
            await Assert.That(calls).IsEqualTo(1);
        }
    }

    /// <summary>Gets or sets the NonPositiveCapacityIsRejected value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NonPositiveCapacityIsRejected()
    {
        await Assert.That(() => new LruQueryCache(0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LruQueryCache(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new FifoQueryCache(0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new FifoQueryCache(-1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Gets or sets the ConcurrentRequestsForResidentKeyInitializeOnce value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ConcurrentRequestsForResidentKeyInitializeOnce()
    {
        IQueryCache[] caches = [new LruQueryCache(1), new FifoQueryCache(1)];
        foreach (var cache in caches)
        {
            var calls = 0;
            var values = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
                cache.GetOrAdd("key", () =>
                {
                    Interlocked.Increment(ref calls);
                    return NewValue();
                }))));
            await Assert.That(calls).IsEqualTo(1);
            await Assert.That(values.All(value => ReferenceEquals(value, values[0]))).IsTrue();
        }
    }

    /// <summary>Gets or sets the ConcurrentInsertsRespectCapacity value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ConcurrentInsertsRespectCapacity()
    {
        IQueryCache[] caches = [new LruQueryCache(10), new FifoQueryCache(10)];
        foreach (var cache in caches)
        {
            var values = await Task.WhenAll(Enumerable.Range(0, 100).Select(key => Task.Run(() =>
                cache.GetOrAdd(key.ToString(System.Globalization.CultureInfo.InvariantCulture), () => NewValue()))));
            var retained = 0;
            for (var key = 0; key < values.Length; key++)
            {
                if (ReferenceEquals(cache.GetOrAdd(key.ToString(System.Globalization.CultureInfo.InvariantCulture), () => NewValue()), values[key]))
                {
                    retained++;
                }
            }

            await Assert.That(retained <= 10).IsTrue();
        }
    }

    /// <summary>Gets or sets the MostRecentlyUsedCache value.</summary>
    private sealed class MostRecentlyUsedCache : BoundedQueryCache
    {
        /// <summary>Initializes a new instance of the <see cref="MostRecentlyUsedCache"/> class.Gets or sets the MostRecentlyUsedCache value.</summary>
        internal MostRecentlyUsedCache()
            : base(2)
        {
        }

        /// <summary>Gets the Events value.</summary>
        internal List<string> Events { get; } = [];

        /// <summary>Gets a value indicating whether gets or sets the UpdateOrderOnAccess value.</summary>
        protected override bool UpdateOrderOnAccess => true;

        /// <summary>Gets or sets the SelectEvictionKey value.</summary>
        /// <param name="keys">The keys value.</param>
        /// <returns>The operation result.</returns>
        protected override string SelectEvictionKey(IEnumerable<string> keys)
        {
            return keys.Last();
        }

        /// <summary>Gets or sets the OnEntryAdded value.</summary>
        /// <param name="key">The key value.</param>
        protected override void OnEntryAdded(string key)
        {
            this.Events.Add("added:" + key);
        }

        /// <summary>Gets or sets the OnEntryAccessed value.</summary>
        /// <param name="key">The key value.</param>
        protected override void OnEntryAccessed(string key)
        {
            this.Events.Add("accessed:" + key);
        }

        /// <summary>Gets or sets the OnEntryEvicted value.</summary>
        /// <param name="key">The key value.</param>
        protected override void OnEntryEvicted(string key)
        {
            this.Events.Add("evicted:" + key);
        }
    }

    /// <summary>Gets or sets the InvalidStrategyCache value.</summary>
    private sealed class InvalidStrategyCache : BoundedQueryCache
    {
        /// <summary>Initializes a new instance of the <see cref="InvalidStrategyCache"/> class.Gets or sets the InvalidStrategyCache value.</summary>
        internal InvalidStrategyCache()
            : base(1)
        {
        }

        /// <summary>Gets or sets the SelectEvictionKey value.</summary>
        /// <param name="keys">The keys value.</param>
        /// <returns>The operation result.</returns>
        protected override string SelectEvictionKey(IEnumerable<string> keys)
        {
            return "not-cached";
        }
    }
}
