using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Middleware
{
    public class PerformanceTrackingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<PerformanceTrackingMiddleware> _logger;
        private readonly IPerformanceMetricsService _metricsService;

        public PerformanceTrackingMiddleware(
            RequestDelegate next,
            ILogger<PerformanceTrackingMiddleware> logger,
            IPerformanceMetricsService metricsService)
        {
            _next = next;
            _logger = logger;
            _metricsService = metricsService;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var stopwatch = Stopwatch.StartNew();
            var requestPath = context.Request.Path.Value ?? "/";
            var method = context.Request.Method;

            // Add a unique identifier to the response headers for correlation
            var requestId = Guid.NewGuid().ToString();
            context.Response.Headers["X-Request-Id"] = requestId;

            try
            {
                // Call the next middleware in the pipeline
                await _next(context);
            }
            finally
            {
                stopwatch.Stop();
                var elapsedMs = stopwatch.ElapsedMilliseconds;
                var statusCode = context.Response.StatusCode;

                // Record the metric in the unified system.
                // Sanitize path for use as a metric name (replace / with _).
                // Normalize numeric-only segments to "id" so that per-resource
                // paths like /api/Manga/1234/page/5 all map to the same key
                // (api_Manga_id_page_id) instead of creating a unique key per
                // request — which would cause unbounded dictionary growth.
                var sanitizedPath = requestPath.Trim('/').Replace('/', '_');
                if (string.IsNullOrEmpty(sanitizedPath)) sanitizedPath = "Root";

                var normalizedSegments = sanitizedPath.Split('_')
                    .Select(s => s.Length > 0 && s.All(char.IsDigit) ? "id" : s);
                var metricName = $"HTTP_{method}_{string.Join('_', normalizedSegments)}";
                _metricsService.RecordMetric(metricName, elapsedMs);
                _metricsService.RecordMetric("HTTP_TotalRequestTime", elapsedMs);

                // Log performance metrics - only INFO for slow requests (>100ms) or errors
                // Skip logging 401 (unauthorized) responses entirely to reduce noise
                if (statusCode != 401)
                {
                    var isSlowRequest = elapsedMs > 100;
                    var isError = statusCode >= 400;

                    if (isSlowRequest || isError)
                    {
                        _logger.LogInformation(
                            "Request {RequestMethod} {RequestPath} completed with status {StatusCode} in {ElapsedMilliseconds}ms [RequestId: {RequestId}]",
                            method, requestPath, statusCode, elapsedMs, requestId);
                    }
                    else
                    {
                        _logger.LogDebug(
                            "Request {RequestMethod} {RequestPath} completed with status {StatusCode} in {ElapsedMilliseconds}ms",
                            method, requestPath, statusCode, elapsedMs);
                    }
                }

                // Add performance metrics to response headers
                if (!context.Response.HasStarted)
                {
                    context.Response.Headers["X-Response-Time-Ms"] = elapsedMs.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }
    }

    // Extension method to add the middleware
    public static class PerformanceTrackingMiddlewareExtensions
    {
        public static IApplicationBuilder UsePerformanceTracking(this IApplicationBuilder builder)
        {
            return builder.UseMiddleware<PerformanceTrackingMiddleware>();
        }
    }
}