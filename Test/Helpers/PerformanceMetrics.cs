using System;
using System.Collections.Generic;
using MangaReaderAPI.Services.Interfaces;
using Xunit.Abstractions;

namespace Test.Helpers
{
    /// <summary>
    /// Simplified interface for performance metrics
    /// </summary>
    public interface IPerformanceMetrics : IPerformanceMetricsService
    {
        /// <summary>
        /// No-op method
        /// </summary>
        void Start();

        /// <summary>
        /// No-op method
        /// </summary>
        void Stop(string operationName);

        /// <summary>
        /// No-op method
        /// </summary>
        void LogAllMetrics();
    }

    /// <summary>
    /// Simplified implementation of performance metrics
    /// </summary>
    public class PerformanceMetrics : IPerformanceMetrics
    {
        /// <summary>
        /// Creates a new instance of PerformanceMetrics
        /// </summary>
        public PerformanceMetrics(ITestOutputHelper? output = null)
        {
            // No-op constructor
        }

        /// <inheritdoc />
        public void Start()
        {
            // No-op implementation
        }

        /// <inheritdoc />
        public void Stop(string operationName)
        {
            // No-op implementation
        }

        /// <inheritdoc />
        public void LogAllMetrics()
        {
            // No-op implementation
        }

        /// <inheritdoc />
        public IDisposable MeasureOperation(string operationName)
        {
            return new NoOpTimer();
        }

        /// <inheritdoc />
        public void RecordMetric(string metricName, long value)
        {
            // No-op implementation
        }

        /// <inheritdoc />
        public long GetMetric(string metricName)
        {
            return 0;
        }

        /// <inheritdoc />
        public Dictionary<string, long> GetAllMetrics()
        {
            return new Dictionary<string, long>();
        }

        /// <inheritdoc />
        public void ResetMetrics()
        {
            // No-op implementation
        }

        /// <summary>
        /// No-op timer implementation
        /// </summary>
        private class NoOpTimer : IDisposable
        {
            public void Dispose() { }
        }
    }
}