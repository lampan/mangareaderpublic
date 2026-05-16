namespace MangaReaderAPI.Data.Models.DTO;

/// <summary>
/// Unified error response format for API errors
/// </summary>
public class ApiErrorResponse
{
    /// <summary>
    /// HTTP status code
    /// </summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// Human-readable error message
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Optional machine-readable error code for specific error types
    /// </summary>
    public string? ErrorCode { get; set; }

    /// <summary>
    /// List of validation errors or multiple error messages
    /// </summary>
    public List<string>? Errors { get; set; }

    /// <summary>
    /// Request trace identifier for debugging
    /// </summary>
    public string? TraceId { get; set; }
}
