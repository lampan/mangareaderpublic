using System;
using System.Collections.Generic;
using MangaReaderAPI.Services.Interfaces;
using Xunit.Abstractions;

namespace Test.Helpers
{
    /// <summary>
    /// Simplified performance metrics that doesn't track anything
    /// </summary>
    public class TestPerformanceMetrics : IPerformanceMetrics
    {
        private readonly ITestOutputHelper? _output;

        /// <summary>
        /// Creates a new instance of TestPerformanceMetrics
        /// </summary>
        public TestPerformanceMetrics(ITestOutputHelper? output = null)
        {
            _output = output;
        }

        /// <summary>
        /// No-op method
        /// </summary>
        public void Start()
        {
            // No-op implementation
        }

        /// <summary>
        /// No-op method
        /// </summary>
        public void Stop(string operationName)
        {
            // No-op implementation
        }

        /// <summary>
        /// No-op method
        /// </summary>
        public void LogAllMetrics()
        {
            // No-op implementation
        }

        /// <summary>
        /// Returns a no-op timer
        /// </summary>
        public IDisposable MeasureOperation(string operationName)
        {
            _output?.WriteLine($"Measuring operation: {operationName}");
            return new NoOpTimer();
        }

        /// <summary>
        /// No-op implementation
        /// </summary>
        public void RecordMetric(string metricName, long value)
        {
            _output?.WriteLine($"Recording metric: {metricName} = {value}");
        }

        /// <summary>
        /// Always returns 0
        /// </summary>
        public long GetMetric(string metricName)
        {
            return 0;
        }

        /// <summary>
        /// Returns an empty dictionary
        /// </summary>
        public Dictionary<string, long> GetAllMetrics()
        {
            return new Dictionary<string, long>();
        }

        /// <summary>
        /// No-op implementation
        /// </summary>
        public void ResetMetrics()
        {
            _output?.WriteLine("Resetting metrics");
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