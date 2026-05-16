using System.Data.Common;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MangaReaderAPI.Data.Interceptors
{
    public class DatabasePerformanceInterceptor : DbCommandInterceptor
    {
        private readonly IPerformanceMetricsService _metricsService;
        private readonly ILogger<DatabasePerformanceInterceptor> _logger;

        public DatabasePerformanceInterceptor(
            IPerformanceMetricsService metricsService,
            ILogger<DatabasePerformanceInterceptor> logger)
        {
            _metricsService = metricsService;
            _logger = logger;
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            // Start timing implicitly controlled by the caller context if needed, 
            // but for simple execution tracking we just use the finished events.
            // EF Core doesn't maintain state across Executing/Executed easily in interceptors 
            // without custom state management, but checking finished duration is simpler.
            return base.ReaderExecuting(command, eventData, result);
        }

        public override DbDataReader ReaderExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result)
        {
            RecordMetrics(command, eventData);
            return base.ReaderExecuted(command, eventData, result);
        }

        public override object? ScalarExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result)
        {
            RecordMetrics(command, eventData);
            return base.ScalarExecuted(command, eventData, result);
        }

        public override int NonQueryExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result)
        {
            RecordMetrics(command, eventData);
            return base.NonQueryExecuted(command, eventData, result);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            RecordMetrics(command, eventData);
            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            RecordMetrics(command, eventData);
            return await base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            RecordMetrics(command, eventData);
            return await base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        private void RecordMetrics(DbCommand command, CommandExecutedEventData eventData)
        {
            try
            {
                var duration = eventData.Duration.TotalMilliseconds;
                var commandText = command.CommandText;

                // Simplified command type extraction
                var commandType = commandText?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpper() ?? "UNKNOWN";

                // Record general DB metrics
                _metricsService.RecordMetric("Database_TotalExecutionTime", (long)duration);
                _metricsService.RecordMetric($"Database_{commandType}", (long)duration);

                // We can be more granular if needed, but this covers the dashboard basics
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to record database metrics");
            }
        }
    }
}
