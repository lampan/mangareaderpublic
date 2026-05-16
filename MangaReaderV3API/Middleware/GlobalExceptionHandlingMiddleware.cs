using System.Diagnostics;
using System.Net;
using System.Text.Json;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Middleware
{
    public class GlobalExceptionHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalExceptionHandlingMiddleware> _logger;
        private readonly IWebHostEnvironment _environment;

        public GlobalExceptionHandlingMiddleware(RequestDelegate next, ILogger<GlobalExceptionHandlingMiddleware> logger, IWebHostEnvironment environment)
        {
            _next = next;
            _logger = logger;
            _environment = environment;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An unhandled exception has occurred.");
                await HandleExceptionAsync(context, ex, _environment.IsDevelopment(), _logger);
            }
        }

        private static Task HandleExceptionAsync(HttpContext context, Exception exception, bool isDevelopment, ILogger logger)
        {
            if (context.Response.HasStarted)
            {
                logger.LogWarning("Skipping error response write because the response has already started.");
                return Task.CompletedTask;
            }

            context.Response.ContentType = "application/json";

            var statusCode = exception switch
            {
                KeyNotFoundException => (int)HttpStatusCode.NotFound,
                UnauthorizedAccessException => (int)HttpStatusCode.Unauthorized,
                ArgumentException or InvalidOperationException => (int)HttpStatusCode.BadRequest,
                _ => (int)HttpStatusCode.InternalServerError
            };

            context.Response.StatusCode = statusCode;

            var response = new ApiErrorResponse
            {
                StatusCode = statusCode,
                Message = statusCode == (int)HttpStatusCode.InternalServerError
                    ? "An internal server error occurred. Please try again later."
                    : exception.Message,
                TraceId = Activity.Current?.Id ?? context.TraceIdentifier,
                Errors = isDevelopment ? [exception.StackTrace ?? "No stack trace available"] : null
            };

            var json = JsonSerializer.Serialize(response);
            return context.Response.WriteAsync(json);
        }
    }

    public static class ExceptionMiddlewareExtensions
    {
        public static IApplicationBuilder UseGlobalExceptionHandling(this IApplicationBuilder builder)
        {
            return builder.UseMiddleware<GlobalExceptionHandlingMiddleware>();
        }
    }
}
