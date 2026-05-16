using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

namespace Test.Performance
{
    [AttributeUsage(AttributeTargets.Class)]
    public class DetailedMetricsAttribute : Attribute, IConfigSource
    {
        public IConfig Config { get; }

        public DetailedMetricsAttribute()
        {
            Config = ManualConfig.Create(DefaultConfig.Instance);
        }
    }

    public class OperationsPerSecondColumn : IColumn
    {
        public string Id => nameof(OperationsPerSecondColumn);
        public string ColumnName => "Ops/sec";
        public bool AlwaysShow => true;
        public ColumnCategory Category => ColumnCategory.Statistics;
        public int PriorityInCategory => 0;
        public bool IsNumeric => true;
        public UnitType UnitType => UnitType.Dimensionless;
        public string Legend => "Operations per second";

        public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
        public bool IsAvailable(Summary summary) => true;

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase)
        {
            var report = summary[benchmarkCase];
            if (report.ResultStatistics == null)
                return "NA";

            var opsPerSecond = 1_000_000_000.0 / report.ResultStatistics.Mean;
            return opsPerSecond.ToString("N2");
        }

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
        {
            return GetValue(summary, benchmarkCase);
        }
    }

    public class MemoryAllocationColumn : IColumn
    {
        public string Id => nameof(MemoryAllocationColumn);
        public string ColumnName => "Allocated";
        public bool AlwaysShow => true;
        public ColumnCategory Category => ColumnCategory.Custom;
        public int PriorityInCategory => 0;
        public bool IsNumeric => true;
        public UnitType UnitType => UnitType.Size;
        public string Legend => "Memory allocated per operation";

        public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
        public bool IsAvailable(Summary summary) => true;

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase)
        {
            var report = summary.Reports.FirstOrDefault(r => r.BenchmarkCase == benchmarkCase);
            if (report?.GcStats == null || !report.GcStats.GetBytesAllocatedPerOperation(benchmarkCase).HasValue)
                return "NA";

            return report.GcStats.GetBytesAllocatedPerOperation(benchmarkCase).Value.ToString("N0") + " B";
        }

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
        {
            return GetValue(summary, benchmarkCase);
        }
    }

    public class GarbageCollectionColumn : IColumn
    {
        public string Id => nameof(GarbageCollectionColumn);
        public string ColumnName => "GC";
        public bool AlwaysShow => true;
        public ColumnCategory Category => ColumnCategory.Custom;
        public int PriorityInCategory => 1;
        public bool IsNumeric => true;
        public UnitType UnitType => UnitType.Dimensionless;
        public string Legend => "GC collections per operation (Gen0 / Gen1 / Gen2)";

        public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
        public bool IsAvailable(Summary summary) => true;

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase)
        {
            var report = summary.Reports.FirstOrDefault(r => r.BenchmarkCase == benchmarkCase);
            if (report?.GcStats == null)
                return "NA";

            return $"{report.GcStats.GetCollectionsCount(0):F2} / {report.GcStats.GetCollectionsCount(1):F2} / {report.GcStats.GetCollectionsCount(2):F2}";
        }

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
        {
            return GetValue(summary, benchmarkCase);
        }
    }

    public class ThreadCountColumn : IColumn
    {
        public string Id => nameof(ThreadCountColumn);
        public string ColumnName => "Threads";
        public bool AlwaysShow => true;
        public ColumnCategory Category => ColumnCategory.Custom;
        public int PriorityInCategory => 2;
        public bool IsNumeric => true;
        public UnitType UnitType => UnitType.Dimensionless;
        public string Legend => "Thread count during benchmark";

        public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
        public bool IsAvailable(Summary summary) => true;

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase)
        {
            return Process.GetCurrentProcess().Threads.Count.ToString();
        }

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
        {
            return GetValue(summary, benchmarkCase);
        }
    }
}