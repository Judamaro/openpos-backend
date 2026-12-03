// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Benchmarks;

/// <summary>Entry point: runs <see cref="ApiBenchmarks"/> and compares the p95 with the targets of the spec.</summary>
internal static class Entry
{
    private static int Main()
    {
        var config = ManualConfig.CreateEmpty()
            .AddJob(Job.Default
                .WithToolchain(InProcessNoEmitToolchain.Instance)
                .WithInvocationCount(1)
                .WithUnrollFactor(1)
                .WithWarmupCount(5)
                .WithIterationCount(100))
            .AddColumnProvider(DefaultColumnProviders.Instance)
            .AddColumn(StatisticColumn.P95, StatisticColumn.Max)
            .AddLogger(BenchmarkDotNet.Loggers.ConsoleLogger.Default)
            .WithOptions(ConfigOptions.DisableOptimizationsValidator);

        var summary = BenchmarkRunner.Run<ApiBenchmarks>(config);

        // Report p95 against the targets of the spec (CFG-03, CAT-04).
        var targets = new Dictionary<string, double>
        {
            ["PasswordLogin"] = 2000,
            ["PinLogin"] = 2000,
            ["SearchBySubstring"] = 150,
            ["SearchAccented"] = 150,
            ["LookupBarcode"] = 50,
            ["LookupSku"] = 50,
        };
        Console.WriteLine();
        Console.WriteLine("Benchmark                      p95 (ms)   target (ms)  result");
        var allMet = true;
        foreach (var report in summary.Reports)
        {
            var name = report.BenchmarkCase.Descriptor.WorkloadMethod.Name;
            var p95 = report.ResultStatistics?.Percentiles.P95 / 1_000_000;
            if (p95 is null || !targets.TryGetValue(name, out var target))
            {
                continue;
            }

            var met = p95 <= target;
            allMet &= met;
            Console.WriteLine($"{name,-30} {p95,8:F1}   {target,11:F0}  {(met ? "OK" : "MISSED")}");
        }

        return allMet ? 0 : 1;
    }
}
