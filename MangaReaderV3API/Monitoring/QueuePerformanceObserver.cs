using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Tasks;
using MassTransit;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Monitoring
{
    /// <summary>
    /// MassTransit observer for tracking queue processing performance.
    /// </summary>
    public class QueuePerformanceObserver : IConsumeObserver
    {
        private readonly IPerformanceMetricsService _metricsService;
        private readonly ILogger<QueuePerformanceObserver> _logger;
        private readonly ConcurrentDictionary<Guid, Stopwatch> _activeOperations = new();

        public QueuePerformanceObserver(IPerformanceMetricsService metricsService, ILogger<QueuePerformanceObserver> logger)
        {
            _metricsService = metricsService;
            _logger = logger;
        }

        public Task PreConsume<T>(ConsumeContext<T> context) where T : class
        {
            if (context.MessageId.HasValue)
            {
                var stopwatch = Stopwatch.StartNew();
                _activeOperations[context.MessageId.Value] = stopwatch;
            }

            _logger.LogDebug("Starting consumption of {MessageType} [MessageId: {MessageId}]", typeof(T).Name, context.MessageId);
            return Task.CompletedTask;
        }

        public Task PostConsume<T>(ConsumeContext<T> context) where T : class
        {
            if (context.MessageId.HasValue && _activeOperations.TryRemove(context.MessageId.Value, out var stopwatch))
            {
                stopwatch.Stop();
                var elapsedMs = stopwatch.ElapsedMilliseconds;

                var messageType = typeof(T).Name;
                _metricsService.RecordMetric($"QueueProcessing_{messageType}", elapsedMs);

                // Track total queue processing time
                _metricsService.RecordMetric("Queue_TotalProcessingTime", elapsedMs);

                _logger.LogInformation("Consumed {MessageType} in {ElapsedMilliseconds}ms [MessageId: {MessageId}]",
                    messageType, elapsedMs, context.MessageId);
            }

            return Task.CompletedTask;
        }

        public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception) where T : class
        {
            if (context.MessageId.HasValue && _activeOperations.TryRemove(context.MessageId.Value, out var stopwatch))
            {
                stopwatch.Stop();
                _logger.LogWarning(exception, "Failed to consume {MessageType} after {ElapsedMilliseconds}ms [MessageId: {MessageId}]",
                    typeof(T).Name, stopwatch.ElapsedMilliseconds, context.MessageId);
            }

            return Task.CompletedTask;
        }
    }
}
