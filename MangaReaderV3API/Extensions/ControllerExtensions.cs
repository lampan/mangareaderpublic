using System.Diagnostics;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Extensions;

/// <summary>
/// Extension methods for consistent API error responses
/// </summary>
public static class ControllerExtensions
{
    /// <summary>
    /// Gets the trace ID for error responses
    /// </summary>
    private static string? GetTraceId(ControllerBase? controller)
    {
        return Activity.Current?.Id ?? controller?.HttpContext?.TraceIdentifier;
    }

    /// <summary>
    /// Creates a standardized error response with the given status code and message
    /// </summary>
    public static ObjectResult ApiError(this ControllerBase controller, int statusCode, string message, string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = statusCode,
            Message = message,
            ErrorCode = errorCode,
            TraceId = GetTraceId(controller)
        };
        return new ObjectResult(response) { StatusCode = statusCode };
    }

    /// <summary>
    /// Creates a 400 Bad Request error response
    /// </summary>
    public static BadRequestObjectResult ApiBadRequest(this ControllerBase controller, string message, string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = 400,
            Message = message,
            ErrorCode = errorCode,
            TraceId = GetTraceId(controller)
        };
        return new BadRequestObjectResult(response);
    }

    /// <summary>
    /// Creates a 400 Bad Request error response with multiple errors
    /// </summary>
    public static BadRequestObjectResult ApiBadRequest(this ControllerBase controller, string message, IEnumerable<string> errors, string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = 400,
            Message = message,
            ErrorCode = errorCode,
            Errors = errors.ToList(),
            TraceId = GetTraceId(controller)
        };
        return new BadRequestObjectResult(response);
    }

    /// <summary>
    /// Creates a 401 Unauthorized error response
    /// </summary>
    public static UnauthorizedObjectResult ApiUnauthorized(this ControllerBase controller, string message, string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = 401,
            Message = message,
            ErrorCode = errorCode,
            TraceId = GetTraceId(controller)
        };
        return new UnauthorizedObjectResult(response);
    }

    /// <summary>
    /// Creates a 404 Not Found error response
    /// </summary>
    public static NotFoundObjectResult ApiNotFound(this ControllerBase controller, string message, string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = 404,
            Message = message,
            ErrorCode = errorCode,
            TraceId = GetTraceId(controller)
        };
        return new NotFoundObjectResult(response);
    }

    /// <summary>
    /// Creates a 409 Conflict error response
    /// </summary>
    public static ConflictObjectResult ApiConflict(this ControllerBase controller, string message, string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = 409,
            Message = message,
            ErrorCode = errorCode,
            TraceId = GetTraceId(controller)
        };
        return new ConflictObjectResult(response);
    }

    /// <summary>
    /// Creates a 500 Internal Server Error response
    /// </summary>
    public static ObjectResult ApiServerError(this ControllerBase controller, string message = "An internal server error occurred. Please try again later.", string? errorCode = null)
    {
        var response = new ApiErrorResponse
        {
            StatusCode = 500,
            Message = message,
            ErrorCode = errorCode,
            TraceId = GetTraceId(controller)
        };
        return new ObjectResult(response) { StatusCode = 500 };
    }
}
