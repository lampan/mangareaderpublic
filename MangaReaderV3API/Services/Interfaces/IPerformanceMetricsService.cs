using System.Collections.Generic;
using System.Threading.Tasks;

namespace MangaReaderAPI.Services.Interfaces
{
    /// <summary>
    /// Service for tracking and reporting performance metrics
    /// </summary>
    public interface IPerformanceMetricsService
    {
        /// <summary>
        /// Start measuring a new operation
        /// </summary>
        /// <param name="operationName">Name of the operation</param>
        /// <returns>A disposable timer that will record the metric when disposed</returns>
        IDisposable MeasureOperation(string operationName);

        /// <summary>
        /// Record a metric with the given name and value
        /// </summary>
        /// <param name="metricName">Name of the metric</param>
        /// <param name="value">Value to record</param>
        void RecordMetric(string metricName, long value);

        /// <summary>
        /// Get a specific metric by name
        /// </summary>
        /// <param name="metricName">Name of the metric</param>
        /// <returns>The metric value, or 0 if not found</returns>
        long GetMetric(string metricName);

        /// <summary>
        /// Get all recorded metrics
        /// </summary>
        /// <returns>Dictionary of metric names and their values</returns>
        Dictionary<string, long> GetAllMetrics();

        /// <summary>
        /// Reset all metrics
        /// </summary>
        void ResetMetrics();
    }
}