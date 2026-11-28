// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using Benchmark;

/// <summary>Tests the benchmark README updater.</summary>
public sealed class BenchmarkReportUpdaterTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private const string Readme = "Before\n<!-- benchmark-results:start -->\nOld results\n<!-- benchmark-results:end -->\nAfter\n";

    private const string Measurement = """{"IterationMode":"Workload","IterationStage":"Actual"}""";

    /// <summary>Checks that valid results replace only the marked section.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ValidReportReplacesOnlyMarkedSection()
    {
        var result = BenchmarkReportUpdater.Update(Readme, CreateReport(), "owner/repo", Commit);
        await Assert.That(result.StartsWith("Before\n<!-- benchmark-results:start -->\n", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.EndsWith("\n<!-- benchmark-results:end -->\nAfter\n", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains($"[commit `0123456789ab`](https://github.com/owner/repo/commit/{Commit})", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("CPU, Linux, .NET 10,\nSDK 10.0.100, BenchmarkDotNet 0.15.8.", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("| Library | Simple SELECT | Correlated EXISTS |", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("| SqlKata | 1.50 us / 2.00 KB | 1.50 us / 2.00 KB |", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("Old results", StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Checks that environment fields cannot introduce Markdown separators.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task EnvironmentFieldsAreSanitized()
    {
        var report = CreateReport().Replace("\"CPU\"", "\"CPU\\n|`test\"", StringComparison.Ordinal);
        var result = BenchmarkReportUpdater.Update(Readme, report, "owner/repo", Commit);
        await Assert.That(result.Contains("CPU   test, Linux", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks that partial or invalid results cannot be published.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidBenchmarkResultsAreRejected()
    {
        var report = CreateReport();
        var duplicate = report.Replace("BuilderUncachedCorrelated", "BuilderUncachedSimple", StringComparison.Ordinal);
        var missing = report.Replace("EfCoreCorrelated", "UnexpectedCorrelated", StringComparison.Ordinal);
        var incomplete = CreateReport(measurementCount: 9);
        var invalid = report.Replace("\"Mean\":1500", "\"Mean\":0", StringComparison.Ordinal);
        foreach (var value in new[] { duplicate, missing, incomplete, invalid })
        {
            await Assert.That(() => BenchmarkReportUpdater.Update(Readme, value, "owner/repo", Commit))
                .Throws<InvalidOperationException>();
        }
    }

    /// <summary>Checks that invalid markers and source metadata are rejected.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidMarkersAndMetadataAreRejected()
    {
        var report = CreateReport();
        await Assert.That(() => BenchmarkReportUpdater.Update("No markers", report, "owner/repo", Commit))
            .Throws<InvalidOperationException>();
        await Assert.That(() => BenchmarkReportUpdater.Update(Readme + "<!-- benchmark-results:end -->", report, "owner/repo", Commit))
            .Throws<InvalidOperationException>();
        await Assert.That(() => BenchmarkReportUpdater.Update(Readme, report, "owner/repo", "bad"))
            .Throws<InvalidOperationException>();
        var missingEnvironment = report.Replace("\"RuntimeVersion\":\".NET 10\"", "\"RuntimeVersion\":\"\"", StringComparison.Ordinal);
        await Assert.That(() => BenchmarkReportUpdater.Update(Readme, missingEnvironment, "owner/repo", Commit))
            .Throws<InvalidOperationException>();
    }

    private static string CreateReport(int measurementCount = 10)
    {
        var methods = new[] { "BuilderUncached", "BuilderCached", "SqlKata", "Dapper", "EfCore" };
        var measurements = string.Join(",", Enumerable.Repeat(Measurement, measurementCount));
        var benchmarks = methods.SelectMany(method => new[] { "Simple", "Correlated" }.Select(shape =>
            $$"""{"Method":"{{method}}{{shape}}","Statistics":{"Mean":1500},"Memory":{"BytesAllocatedPerOperation":2048},"Measurements":[{{measurements}}]}"""));
        return $$"""{"HostEnvironmentInfo":{"ProcessorName":"CPU","OsVersion":"Linux","RuntimeVersion":".NET 10","DotNetCliVersion":"10.0.100","BenchmarkDotNetVersion":"0.15.8"},"Benchmarks":[{{string.Join(",", benchmarks)}}]}""";
    }
}
