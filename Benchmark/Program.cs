// This file is part of SqlQueryBuilderAot.

using Benchmark;
using BenchmarkDotNet.Running;

if (args.Length > 0 && args[0] == "--update-readme")
{
    if (args.Length != 3)
    {
        throw new ArgumentException("Usage: --update-readme <report.json> <README.md>");
    }

    BenchmarkReportUpdater.UpdateFile(args[1], args[2]);
}
else
{
    BenchmarkSwitcher.FromAssembly(typeof(QueryBuildingBenchmarks).Assembly).Run(args);
}
