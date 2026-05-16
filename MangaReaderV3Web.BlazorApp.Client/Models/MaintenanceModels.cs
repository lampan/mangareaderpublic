namespace MangaReaderV3Web.BlazorApp.Client.Models;

/// <summary>
/// Result of a health check operation.
/// </summary>
public class HealthCheckResultDTO
{
    public int TotalChecked { get; set; }
    public int HealthyCount { get; set; }
    public int IssueCount { get; set; }
    public int RepairedCount { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public List<HealthIssueDTO> Issues { get; set; } = [];
}

/// <summary>
/// Represents a single health issue detected during a health check.
/// </summary>
public class HealthIssueDTO
{
    public int? MangaId { get; set; }
    public int? CategoryId { get; set; }
    public string Title { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string IssueType { get; set; } = "";
    public string Details { get; set; } = "";
    public bool CanAutoRepair { get; set; }
    public bool WasRepaired { get; set; }
    public string? SuggestedAction { get; set; }
}

/// <summary>
/// SignalR message for maintenance progress.
/// </summary>
public class MaintenanceProgressMessage
{
    public string? JobType { get; set; }
    public int Percent { get; set; }
    public string? Status { get; set; }
    public string? Message { get; set; }
}

/// <summary>
/// SignalR message for maintenance job completion.
/// </summary>
public class MaintenanceCompletedMessage
{
    public string? JobType { get; set; }
    public bool Success { get; set; }
    public string? Message { get; set; }
    public object? Result { get; set; }
}

// Note: Purge DTOs (PurgeConfirmationRequest, PurgeJobHistoryRequest, PurgeResultDTO, FullResetResultDTO)
// are now generated in MangaReaderV3Web.Generated.MangaApiClient.cs - do not duplicate here.
