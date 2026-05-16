namespace MangaReaderAPI.Data.Models.DTO;

// === Summary DTOs (for dashboard) ===

/// <summary>
/// Overview of system health and maintenance status.
/// </summary>
public class MaintenanceSummaryDTO
{
    public int TotalManga { get; set; }
    public int MangaWithMissingFiles { get; set; }
    public int MangaWithMissingThumbnails { get; set; }
    public int MangaWithCorruptArchives { get; set; }
    public int EmptyCategories { get; set; }
    public int CategoriesWithBrokenParent { get; set; }
    public int OrphanedRecords { get; set; }
    public DateTimeOffset? LastHealthCheck { get; set; }
    public DateTimeOffset? LastOrphanCleanup { get; set; }
}

// === Health Check DTOs ===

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
    public string IssueType { get; set; } = ""; // MissingFile, MissingThumbnail, CorruptArchive, EmptyCategory, BrokenParent
    public string Details { get; set; } = "";
    public bool CanAutoRepair { get; set; }
    public bool WasRepaired { get; set; }
    public string? SuggestedAction { get; set; } // DeleteFromDB, RegenerateThumbnail, RemoveCategory
}

/// <summary>
/// Issue types detected by health check.
/// </summary>
public static class HealthIssueTypes
{
    public const string MissingFile = "MissingFile";
    public const string MissingThumbnail = "MissingThumbnail";
    public const string CorruptArchive = "CorruptArchive";
    public const string EmptyCategory = "EmptyCategory";
    public const string BrokenParent = "BrokenParent";
    public const string OrphanedRecord = "OrphanedRecord";
}

/// <summary>
/// Suggested repair actions for health issues.
/// </summary>
public static class RepairActions
{
    public const string DeleteFromDB = "DeleteFromDB";
    public const string RegenerateThumbnail = "RegenerateThumbnail";
    public const string RemoveCategory = "RemoveCategory";
    public const string FixParentReference = "FixParentReference";
}

// === Orphan Cleanup DTOs ===

/// <summary>
/// Result of an orphan cleanup operation.
/// </summary>
public class OrphanCleanupResultDTO
{
    public int OrphanedCount { get; set; }
    public int DeletedCount { get; set; }
    public bool IsDryRun { get; set; }
    public List<OrphanedMangaDTO> Records { get; set; } = [];
}

/// <summary>
/// Represents an orphaned manga record (file no longer exists).
/// </summary>
public class OrphanedMangaDTO
{
    public int MangaId { get; set; }
    public string Title { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string? ThumbnailPath { get; set; }
    public DateTimeOffset? DateAdded { get; set; }
    public string? CategoryName { get; set; }
}

// === Category Repair DTOs ===

/// <summary>
/// Result of a category repair operation.
/// </summary>
public class CategoryRepairResultDTO
{
    public int TimestampsUpdated { get; set; }
    public int BrokenReferencesFixed { get; set; }
    public int EmptyCategoriesRemoved { get; set; }
    public List<string> AffectedCategories { get; set; } = [];
}

// === Request DTOs ===

/// <summary>
/// Request to trigger a health check.
/// </summary>
public class TriggerHealthCheckRequest
{
    /// <summary>
    /// Specific directory to check. Null = check all.
    /// </summary>
    public string? DirectoryPath { get; set; }

    /// <summary>
    /// Automatically queue repair jobs for fixable issues.
    /// </summary>
    public bool AutoRepair { get; set; }
}

/// <summary>
/// Request to trigger orphan cleanup.
/// </summary>
public class TriggerOrphanCleanupRequest
{
    /// <summary>
    /// If true, only counts orphans without deleting.
    /// </summary>
    public bool DryRun { get; set; } = true;

    /// <summary>
    /// Number of records to process per batch.
    /// </summary>
    public int BatchSize { get; set; } = 100;
}

/// <summary>
/// Request to trigger category repair.
/// </summary>
public class TriggerCategoryRepairRequest
{
    public bool UpdateTimestamps { get; set; } = true;
    public bool FixBrokenReferences { get; set; } = true;
    public bool RemoveEmpty { get; set; }
}

/// <summary>
/// Request to trigger thumbnail repair.
/// </summary>
public class TriggerThumbnailRepairRequest
{
    public int BatchSize { get; set; } = 50;
}

/// <summary>
/// Request to bulk delete manga.
/// </summary>
public class BulkDeleteMangaRequest
{
    public List<int> MangaIds { get; set; } = [];
    public bool DeleteThumbnails { get; set; } = true;
}

/// <summary>
/// Request to bulk delete categories.
/// </summary>
public class BulkDeleteCategoriesRequest
{
    public List<int> CategoryIds { get; set; } = [];
    public bool MoveMangaToRoot { get; set; } = true;
}

/// <summary>
/// Request to queue a specific repair action.
/// </summary>
public class QueueRepairActionRequest
{
    /// <summary>
    /// Type of action: DeleteManga, RegenerateThumbnail, RemoveCategory
    /// </summary>
    public string ActionType { get; set; } = "";
    public int? MangaId { get; set; }
    public int? CategoryId { get; set; }
}

// === Maintenance Job History ===

/// <summary>
/// Represents a maintenance job in history.
/// </summary>
public class MaintenanceJobHistoryDTO
{
    public long Id { get; set; }
    public string JobType { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long? DurationMs { get; set; }
    public string? Details { get; set; }
    public string? ErrorMessage { get; set; }
}

// === File Move Detection ===

/// <summary>
/// Result of checking if a file deletion was actually a move.
/// </summary>
public class FileMoveCheckResult
{
    public bool WasMove { get; set; }
    public string? NewFilePath { get; set; }
    public int? MangaId { get; set; }
}

// === Purge Operations ===

/// <summary>
/// Request for purge operations requiring typed confirmation.
/// </summary>
public class PurgeConfirmationRequest
{
    /// <summary>
    /// Must be "DELETE" for standard purges or "RESET ALL DATA" for full reset.
    /// </summary>
    public string Confirmation { get; set; } = "";
}

/// <summary>
/// Request for purging job history with optional age filter.
/// </summary>
public class PurgeJobHistoryRequest
{
    public string Confirmation { get; set; } = "";
    /// <summary>
    /// Only delete records older than this many days. Null = delete all.
    /// </summary>
    public int? OlderThanDays { get; set; }
}

/// <summary>
/// Result of a purge operation.
/// </summary>
public class PurgeResultDTO
{
    public int RecordsAffected { get; set; }
    public int FilesDeleted { get; set; }
    public string Message { get; set; } = "";
}

/// <summary>
/// Result of a full database reset.
/// </summary>
public class FullResetResultDTO
{
    public int MangaDeleted { get; set; }
    public int CategoriesDeleted { get; set; }
    public int ThumbnailsDeleted { get; set; }
    public int FavoritesDeleted { get; set; }
    public int ReadingProgressDeleted { get; set; }
    public int JobHistoryDeleted { get; set; }
    public string Message { get; set; } = "";
}
