using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Services
{
    /// <summary>
    /// Enhanced implementation of the performance metrics service
    /// </summary>
    public partial class PerformanceMetricsService : IPerformanceMetricsService, IDisposable
    {
        private readonly ILogger<PerformanceMetricsService> _logger;
        private readonly ISystemConfigService? _configService;
        private readonly ConcurrentDictionary<string, long> _metrics = new();
        private readonly ConcurrentDictionary<string, ConcurrentQueue<long>> _metricHistory = new();
        private readonly ConcurrentDictionary<string, OperationStatistics> _statistics = new();
        private int _historyLimit => _configService?.GetValue("Performance.MetricsHistoryLimit", 100) ?? 100;
        private long _totalOperations;
        private readonly Timer _reportingTimer;
        private TimeSpan _reportingInterval => TimeSpan.FromMinutes(_configService?.GetValue("Performance.ReportingIntervalMinutes", 5) ?? 5);
        private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

        /// <summary>
        /// Creates a new instance of PerformanceMetricsService
        /// </summary>
        public PerformanceMetricsService(ILogger<PerformanceMetricsService> logger, ISystemConfigService? configService = null)
        {
            _logger = logger;
            _configService = configService;

            // Set up periodic reporting
            var interval = _reportingInterval;
            _reportingTimer = new Timer(ReportPerformanceMetrics, null, interval, interval);
        }

        /// <inheritdoc />
        public IDisposable MeasureOperation(string operationName)
        {
            Interlocked.Increment(ref _totalOperations);
            return new OperationTimer(this, operationName, _logger);
        }

        /// <inheritdoc />
        public void RecordMetric(string metricName, long value)
        {
            // Update the current value
            _metrics[metricName] = value;

            // Add to history
            _metricHistory.AddOrUpdate(
                metricName,
                _ =>
                {
                    var queue = new ConcurrentQueue<long>();
                    queue.Enqueue(value);
                    return queue;
                },
                (_, queue) =>
                {
                    queue.Enqueue(value);
                    // Keep only the most recent measurements
                    while (queue.Count > _historyLimit)
                    {
                        queue.TryDequeue(out var ignoredValue);
                    }
                    return queue;
                });

            // Update statistics
            _statistics.AddOrUpdate(
                metricName,
                new OperationStatistics
                {
                    Count = 1,
                    TotalTime = value,
                    MinTime = value,
                    MaxTime = value,
                    LastExecutionTime = DateTime.UtcNow
                },
                (_, stats) =>
                {
                    return new OperationStatistics
                    {
                        Count = stats.Count + 1,
                        TotalTime = stats.TotalTime + value,
                        MinTime = Math.Min(stats.MinTime, value),
                        MaxTime = Math.Max(stats.MaxTime, value),
                        LastExecutionTime = DateTime.UtcNow
                    };
                });

            // Log the metric
            LogPerformanceMetric(_logger, metricName, value);
        }

        /// <inheritdoc />
        public long GetMetric(string metricName)
        {
            return _metrics.TryGetValue(metricName, out var value) ? value : 0;
        }

        /// <inheritdoc />
        public Dictionary<string, long> GetAllMetrics()
        {
            return _metrics.ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        /// <inheritdoc />
        public void ResetMetrics()
        {
            _metrics.Clear();
            _metricHistory.Clear();
            _statistics.Clear();
            Interlocked.Exchange(ref _totalOperations, 0);
        }

        /// <summary>
        /// Get the average value of a metric over its history
        /// </summary>
        /// <param name="metricName">Name of the metric</param>
        /// <returns>The average value, or 0 if not found</returns>
        public double GetAverageMetric(string metricName)
        {
            if (_metricHistory.TryGetValue(metricName, out var history) && history.Count > 0)
            {
                var snapshot = history.ToArray();
                return snapshot.Length > 0 ? snapshot.Average() : 0;
            }
            return 0;
        }

        /// <summary>
        /// Get the minimum value of a metric over its history
        /// </summary>
        /// <param name="metricName">Name of the metric</param>
        /// <returns>The minimum value, or 0 if not found</returns>
        public long GetMinMetric(string metricName)
        {
            if (_metricHistory.TryGetValue(metricName, out var history) && history.Count > 0)
            {
                var snapshot = history.ToArray();
                return snapshot.Length > 0 ? snapshot.Min() : 0;
            }
            return 0;
        }

        /// <summary>
        /// Get the maximum value of a metric over its history
        /// </summary>
        /// <param name="metricName">Name of the metric</param>
        /// <returns>The maximum value, or 0 if not found</returns>
        public long GetMaxMetric(string metricName)
        {
            if (_metricHistory.TryGetValue(metricName, out var history) && history.Count > 0)
            {
                var snapshot = history.ToArray();
                return snapshot.Length > 0 ? snapshot.Max() : 0;
            }
            return 0;
        }

        /// <summary>
        /// Get detailed statistics for all operations
        /// </summary>
        /// <returns>Dictionary of operation names and their statistics</returns>
        public Dictionary<string, OperationStatistics> GetAllStatistics()
        {
            return _statistics.ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        /// <summary>
        /// Get the total number of operations measured
        /// </summary>
        /// <returns>Total operation count</returns>
        public long GetTotalOperationCount()
        {
            return Interlocked.Read(ref _totalOperations);
        }

        /// <summary>
        /// Get performance metrics as JSON for visualization
        /// </summary>
        /// <returns>JSON string with performance data</returns>
        public string GetMetricsAsJson()
        {
            var data = new
            {
                TotalOperations = GetTotalOperationCount(),
                Metrics = GetAllMetrics(),
                Statistics = GetAllStatistics().ToDictionary(
                    kv => kv.Key,
                    kv => new
                    {
                        Count = kv.Value.Count,
                        AverageTime = kv.Value.Count > 0 ? kv.Value.TotalTime / kv.Value.Count : 0,
                        MinTime = kv.Value.MinTime,
                        MaxTime = kv.Value.MaxTime,
                        LastExecutionTime = kv.Value.LastExecutionTime
                    })
            };

            return JsonSerializer.Serialize(data, _jsonOptions);
        }

        /// <summary>
        /// Get the top N slowest operations
        /// </summary>
        /// <param name="count">Number of operations to return</param>
        /// <returns>Dictionary of operation names and their average execution time</returns>
        public Dictionary<string, double> GetSlowestOperations(int count = 10)
        {
            return _statistics
                .Where(s => s.Value.Count > 0)
                .OrderByDescending(s => s.Value.TotalTime / s.Value.Count)
                .Take(count)
                .ToDictionary(
                    s => s.Key,
                    s => (double)s.Value.TotalTime / s.Value.Count);
        }

        /// <summary>
        /// Get the most frequently executed operations
        /// </summary>
        /// <param name="count">Number of operations to return</param>
        /// <returns>Dictionary of operation names and their execution count</returns>
        public Dictionary<string, long> GetMostFrequentOperations(int count = 10)
        {
            return _statistics
                .OrderByDescending(s => s.Value.Count)
                .Take(count)
                .ToDictionary(
                    s => s.Key,
                    s => s.Value.Count);
        }

        /// <summary>
        /// Periodically report performance metrics
        /// </summary>
        private void ReportPerformanceMetrics(object? state)
        {
            if (_statistics.IsEmpty) return;

            LogPerformanceReport(_logger, GetTotalOperationCount());

            var slowestOps = GetSlowestOperations(5);
            LogSlowestOpsHeader(_logger);
            foreach (var op in slowestOps)
            {
                LogSlowestOp(_logger, op.Key, op.Value);
            }

            var frequentOps = GetMostFrequentOperations(5);
            LogFrequentOpsHeader(_logger);
            foreach (var op in frequentOps)
            {
                LogFrequentOp(_logger, op.Key, op.Value);
            }
        }

        /// <summary>
        /// Timer class for measuring operation duration
        /// </summary>
        private class OperationTimer : IDisposable
        {
            private readonly Stopwatch _stopwatch;
            private readonly string _operationName;
            private readonly PerformanceMetricsService _service;
            private readonly ILogger _logger;
            private bool _disposed;

            public OperationTimer(PerformanceMetricsService service, string operationName, ILogger logger)
            {
                _service = service;
                _operationName = operationName;
                _logger = logger;
                _stopwatch = Stopwatch.StartNew();
                LogStartingOperation(_logger, _operationName);
            }

            public void Dispose()
            {
                if (_disposed) return;

                _stopwatch.Stop();
                var elapsed = _stopwatch.ElapsedMilliseconds;
                _service.RecordMetric(_operationName, elapsed);
                LogCompletedOperation(_logger, _operationName, elapsed);
                _disposed = true;
            }
        }

        public void Dispose()
        {
            _reportingTimer.Dispose();
            GC.SuppressFinalize(this);
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "Performance metric: {MetricName} = {Value}ms")]
        static partial void LogPerformanceMetric(ILogger logger, string metricName, long value);

        [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Performance Report - Total Operations: {TotalOperations}")]
        static partial void LogPerformanceReport(ILogger logger, long totalOperations);

        [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Top 5 Slowest Operations:")]
        static partial void LogSlowestOpsHeader(ILogger logger);

        [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "  - {OperationName}: {AverageTime}ms")]
        static partial void LogSlowestOp(ILogger logger, string operationName, double averageTime);

        [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Top 5 Most Frequent Operations:")]
        static partial void LogFrequentOpsHeader(ILogger logger);

        [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "  - {OperationName}: {Count} executions")]
        static partial void LogFrequentOp(ILogger logger, string operationName, long count);

        [LoggerMessage(EventId = 7, Level = LogLevel.Debug, Message = "Starting operation: {OperationName}")]
        static partial void LogStartingOperation(ILogger logger, string operationName);

        [LoggerMessage(EventId = 8, Level = LogLevel.Debug, Message = "Completed operation: {OperationName} in {ElapsedMilliseconds}ms")]
        static partial void LogCompletedOperation(ILogger logger, string operationName, long elapsedMilliseconds);
    }

    /// <summary>
    /// Statistics for an operation
    /// </summary>
    public class OperationStatistics
    {
        /// <summary>
        /// Number of times the operation was executed
        /// </summary>
        public long Count { get; set; }

        /// <summary>
        /// Total time spent executing the operation (ms)
        /// </summary>
        public long TotalTime { get; set; }

        /// <summary>
        /// Minimum execution time (ms)
        /// </summary>
        public long MinTime { get; set; } = long.MaxValue;

        /// <summary>
        /// Maximum execution time (ms)
        /// </summary>
        public long MaxTime { get; set; }

        /// <summary>
        /// Average execution time (ms)
        /// </summary>
        public double AverageTime => Count > 0 ? (double)TotalTime / Count : 0;

        /// <summary>
        /// Last time the operation was executed
        /// </summary>
        public DateTime LastExecutionTime { get; set; }
    }
}
