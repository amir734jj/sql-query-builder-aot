// This file is part of SqlQueryBuilderAot.

namespace Benchmark;

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdown;

/// <summary>Updates the README from a complete benchmark report.</summary>
internal static class BenchmarkReportUpdater
{
    private const string StartMarker = "<!-- benchmark-results:start -->";
    private const string EndMarker = "<!-- benchmark-results:end -->";
    private static readonly (string Label, string Method)[] Methods =
    [
        ("This library, no SQL cache", "BuilderUncached"),
        ("This library, LRU cache hit", "BuilderCached"),
        ("SqlKata", "SqlKata"),
        ("Dapper.SqlBuilder", "Dapper"),
        ("EF Core SQLite", "EfCore"),
    ];

    /// <summary>Writes benchmark results to a README file.</summary>
    /// <param name="reportPath">The BenchmarkDotNet JSON report path.</param>
    /// <param name="readmePath">The README path.</param>
    internal static void UpdateFile(string reportPath, string readmePath)
    {
        var report = File.ReadAllText(reportPath);
        var readme = File.ReadAllText(readmePath);
        var updated = Update(
            readme,
            report,
            Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") ?? string.Empty,
            Environment.GetEnvironmentVariable("GITHUB_SHA") ?? string.Empty);
        File.WriteAllText(readmePath, updated);
    }

    /// <summary>Replaces the marked results section after validating the report.</summary>
    /// <param name="readme">The original README.</param>
    /// <param name="report">The BenchmarkDotNet JSON report.</param>
    /// <param name="repository">The GitHub repository.</param>
    /// <param name="commit">The measured commit SHA.</param>
    /// <returns>The updated README.</returns>
    internal static string Update(string readme, string report, string repository, string commit)
    {
        if (!Regex.IsMatch(repository, @"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z") ||
            !Regex.IsMatch(commit, @"\A[a-fA-F0-9]{40}\z"))
        {
            throw new InvalidOperationException("A valid GitHub repository and source commit are required.");
        }

        var start = readme.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = readme.IndexOf(EndMarker, StringComparison.Ordinal);
        if (start < 0 || end < start || start != readme.LastIndexOf(StartMarker, StringComparison.Ordinal) ||
            end != readme.LastIndexOf(EndMarker, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("README must contain one ordered pair of benchmark result markers.");
        }

        using var document = JsonDocument.Parse(report);
        var root = document.RootElement;
        var benchmarks = root.GetProperty("Benchmarks");
        if (benchmarks.GetArrayLength() != Methods.Length * 2)
        {
            throw new InvalidOperationException("The benchmark report must contain all ten comparison cases.");
        }

        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var benchmark in benchmarks.EnumerateArray())
        {
            var name = benchmark.GetProperty("Method").GetString();
            var mean = benchmark.GetProperty("Statistics").GetProperty("Mean").GetDouble();
            var allocated = benchmark.GetProperty("Memory").GetProperty("BytesAllocatedPerOperation").GetDouble();
            var measurements = benchmark.GetProperty("Measurements").EnumerateArray().Count(measurement =>
                measurement.GetProperty("IterationMode").GetString() == "Workload" &&
                measurement.GetProperty("IterationStage").GetString() == "Actual");
            if (string.IsNullOrEmpty(name) || !double.IsFinite(mean) || mean <= 0 ||
                !double.IsFinite(allocated) || allocated < 0 || measurements != 10 ||
                !results.TryAdd(name, $"{(mean / 1000).ToString("F2", CultureInfo.InvariantCulture)} us / {(allocated / 1024).ToString("F2", CultureInfo.InvariantCulture)} KB"))
            {
                throw new InvalidOperationException($"Incomplete or invalid benchmark result: {name}");
            }
        }

        var environment = root.GetProperty("HostEnvironmentInfo");
        var processor = EnvironmentField(environment, "ProcessorName");
        var os = EnvironmentField(environment, "OsVersion");
        var runtime = EnvironmentField(environment, "RuntimeVersion");
        var sdk = EnvironmentField(environment, "DotNetCliVersion");
        var benchmarkDotNet = EnvironmentField(environment, "BenchmarkDotNetVersion");
        var link = new MarkdownLink(
            new MarkdownText("commit ").Append(new MarkdownInlineCode(commit[..12])),
            $"https://github.com/{repository}/commit/{commit}");
        var summary = new MarkdownText("Results for ").Append(link)
            .Append($":\n{processor}, {os}, {runtime},\n")
            .Append($"SDK {sdk}, BenchmarkDotNet {benchmarkDotNet}.\n")
            .Append("One launch, 5 warmups, 10 measurements; mean time and managed allocation per operation.");
        var table = new MarkdownTable(new MarkdownTableHeader(
            new MarkdownTableHeaderCell("Library"),
            new MarkdownTableHeaderCell("Simple SELECT", MarkdownTableTextAlignment.Right),
            new MarkdownTableHeaderCell("Correlated EXISTS", MarkdownTableTextAlignment.Right)));
        foreach (var (label, method) in Methods)
        {
            if (!results.TryGetValue(method + "Simple", out var simple) ||
                !results.TryGetValue(method + "Correlated", out var correlated))
            {
                throw new InvalidOperationException($"Missing benchmark results for {label}.");
            }

            table.AddRow(new MarkdownTableRow(label, simple, correlated));
        }

        var content = new MarkdownDocument().Append(new MarkdownParagraph(summary)).Append(table)
            .ToString().Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');
        return string.Concat(readme.AsSpan(0, start + StartMarker.Length), "\n" + content + "\n", readme.AsSpan(end));
    }

    private static string EnvironmentField(JsonElement environment, string name)
    {
        var value = environment.GetProperty(name).GetString();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"The benchmark report is missing environment information: {name}.");
        }

        return value.Replace('\r', ' ').Replace('\n', ' ').Replace('|', ' ').Replace('`', ' ');
    }
}
