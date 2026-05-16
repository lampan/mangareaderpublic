using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers;

/// <summary>
/// Controller for system maintenance operations including health checks,
/// orphan cleanup, category repair, and bulk operations.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class MaintenanceController(
    IMaintenanceRepository maintenanceRepository,
    IPublishEndpoint publishEndpoint,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService,
    ICacheService cacheService,
    ILogger<MaintenanceController> logger) : ControllerBase
{
    // === Dashboard Endpoints ===

    /// <summary>
    /// Gets a summary of system health status including counts of issues.
    /// </summary>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(MaintenanceSummaryDTO), StatusCodes.Status200OK)]
    public async Task<ActionResult<MaintenanceSummaryDTO>> GetSummary()
    {
        var summary = await maintenanceRepository.GetMaintenanceSummaryAsync();
        return Ok(summary);
    }

    /// <summary>
    /// Gets maintenance job history from the JobHistory table.
    /// </summary>
    [HttpGet("history")]
    [ProducesResponseType(typeof(List<MaintenanceJobHistoryDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<MaintenanceJobHistoryDTO>>> GetHistory([FromQuery] int limit = 20)
    {
        var maintenanceJobTypes = new[]
        {
            JobTypes.ProcessFileDeleted,
            JobTypes.RunHealthCheck,
            JobTypes.CleanOrphanedManga,
            JobTypes.RepairCategories,
            JobTypes.RepairThumbnails,
            JobTypes.PruneOrphanThumbnails,
            JobTypes.BulkDeleteManga,
            JobTypes.BulkDeleteCategories
        };

        var allHistory = await jobHistoryService.GetJobHistoryAsync(limit * 3);

        var maintenanceHistory = allHistory
            .Where(j => maintenanceJobTypes.Contains(j.JobType))
            .Take(limit)
            .Select(j => new MaintenanceJobHistoryDTO
            {
                Id = j.Id,
                JobType = j.JobType ?? j.JobName,
                Status = j.Status,
                StartedAt = new DateTimeOffset(j.StartedAt, TimeSpan.Zero),
                CompletedAt = j.CompletedAt.HasValue ? new DateTimeOffset(j.CompletedAt.Value, TimeSpan.Zero) : null,
                DurationMs = j.DurationMs,
                Details = j.Details,
                ErrorMessage = j.ErrorMessage
            })
            .ToList();

        return Ok(maintenanceHistory);
    }

    // === Preview Endpoints (read-only, for admin to review before action) ===

    /// <summary>
    /// Gets a preview of orphaned manga records (files that no longer exist).
    /// </summary>
    [HttpGet("orphans")]
    [ProducesResponseType(typeof(List<OrphanedMangaDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<OrphanedMangaDTO>>> GetOrphans([FromQuery] int limit = 100)
    {
        var orphans = await maintenanceRepository.FindOrphanedMangaAsync(limit);
        return Ok(orphans);
    }

    /// <summary>
    /// Gets a list of empty categories (categories with no manga).
    /// </summary>
    [HttpGet("empty-categories")]
    [ProducesResponseType(typeof(List<CategoryDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<CategoryDTO>>> GetEmptyCategories()
    {
        var emptyCategories = await maintenanceRepository.GetEmptyCategoriesAsync();
        return Ok(emptyCategories);
    }

    /// <summary>
    /// Gets a list of categories with broken parent references.
    /// </summary>
    [HttpGet("broken-categories")]
    [ProducesResponseType(typeof(List<CategoryDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<CategoryDTO>>> GetBrokenCategories()
    {
        var brokenCategories = await maintenanceRepository.GetCategoriesWithBrokenParentAsync();
        return Ok(brokenCategories);
    }

    /// <summary>
    /// Gets a list of manga with missing thumbnails.
    /// </summary>
    [HttpGet("missing-thumbnails")]
    [ProducesResponseType(typeof(List<MangaThumbnailStatusDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<MangaThumbnailStatusDTO>>> GetMissingThumbnails([FromQuery] int limit = 100)
    {
        var manga = await maintenanceRepository.GetMangaWithMissingThumbnailsAsync(limit);

        var result = manga.Select(m => new MangaThumbnailStatusDTO
        {
            MangaId = m.MangaId,
            Title = m.Title ?? "Unknown",
            FilePath = m.FilePath ?? "",
            ThumbnailPath = m.ThumbnailPath,
            HasThumbnail = !string.IsNullOrEmpty(m.ThumbnailPath)
        }).ToList();

        return Ok(result);
    }

    // === Job Trigger Endpoints (queue jobs via MassTransit) ===

    /// <summary>
    /// Triggers a comprehensive health check of the system.
    /// </summary>
    [HttpPost("health-check")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> TriggerHealthCheck([FromBody] TriggerHealthCheckRequest request)
    {
        // Check if a health check is already running (UX: immediate feedback)
        var isRunning = await pendingJobService.IsJobPendingAsync(JobTypes.RunHealthCheck, "health-check");
        if (isRunning)
        {
            return Conflict(new { Message = "A health check is already running" });
        }

        // Note: Pending job is created by the consumer to ensure consistency
        await publishEndpoint.Publish<IRunHealthCheckJob>(new
        {
            DirectoryPath = request.DirectoryPath,
            AutoRepair = request.AutoRepair
        });

        logger.LogInformation("Queued health check job. Directory: {Directory}, AutoRepair: {AutoRepair}",
            request.DirectoryPath ?? "ALL", request.AutoRepair);

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.RunHealthCheck,
            Message = "Health check job queued"
        });
    }

    /// <summary>
    /// Triggers orphan cleanup to remove records for files that no longer exist.
    /// </summary>
    [HttpPost("cleanup-orphans")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> TriggerOrphanCleanup([FromBody] TriggerOrphanCleanupRequest request)
    {
        // Check if cleanup is already running (UX: immediate feedback)
        var isRunning = await pendingJobService.IsJobPendingAsync(JobTypes.CleanOrphanedManga, "orphan-cleanup");
        if (isRunning)
        {
            return Conflict(new { Message = "An orphan cleanup is already running" });
        }

        // Note: Pending job is created by the consumer to ensure consistency
        await publishEndpoint.Publish<ICleanOrphanedMangaJob>(new
        {
            DryRun = request.DryRun,
            BatchSize = request.BatchSize
        });

        logger.LogInformation("Queued orphan cleanup job. DryRun: {DryRun}, BatchSize: {BatchSize}",
            request.DryRun, request.BatchSize);

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.CleanOrphanedManga,
            Message = request.DryRun ? "Orphan preview job queued" : "Orphan cleanup job queued"
        });
    }

    /// <summary>
    /// Triggers category repair operations.
    /// </summary>
    [HttpPost("repair-categories")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> TriggerCategoryRepair([FromBody] TriggerCategoryRepairRequest request)
    {
        // Check if repair is already running (UX: immediate feedback)
        var isRunning = await pendingJobService.IsJobPendingAsync(JobTypes.RepairCategories, "category-repair");
        if (isRunning)
        {
            return Conflict(new { Message = "A category repair is already running" });
        }

        // Note: Pending job is created by the consumer to ensure consistency
        await publishEndpoint.Publish<IRepairCategoriesJob>(new
        {
            UpdateTimestamps = request.UpdateTimestamps,
            FixBrokenReferences = request.FixBrokenReferences,
            RemoveEmpty = request.RemoveEmpty
        });

        logger.LogInformation("Queued category repair job. UpdateTimestamps: {Update}, FixBroken: {Fix}, RemoveEmpty: {Remove}",
            request.UpdateTimestamps, request.FixBrokenReferences, request.RemoveEmpty);

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.RepairCategories,
            Message = "Category repair job queued"
        });
    }

    /// <summary>
    /// Triggers thumbnail regeneration for manga with missing or stale thumbnails.
    /// Finds both: manga with null ThumbnailPath AND manga where thumbnail file doesn't exist.
    /// Clears stale paths before regenerating.
    /// </summary>
    [HttpPost("repair-thumbnails")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> TriggerThumbnailRepair([FromBody] TriggerThumbnailRepairRequest request)
    {
        var manga = await maintenanceRepository.GetMangaWithMissingThumbnailsAsync(request.BatchSize);

        if (manga.Count == 0)
        {
            return Ok(new { Message = "No manga with missing or stale thumbnails found" });
        }

        var queuedCount = 0;
        var clearedStaleCount = 0;

        foreach (var m in manga)
        {
            try
            {
                // Clear stale thumbnail path if file doesn't exist (keeps DB consistent while job runs)
                if (!string.IsNullOrEmpty(m.ThumbnailPath))
                {
                    await maintenanceRepository.ClearStaleThumbnailPathAsync(m.MangaId);
                    clearedStaleCount++;
                }

                // Add pending job tracking to prevent duplicates
                var referenceId = m.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!await pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, referenceId))
                {
                    logger.LogDebug("Thumbnail job already pending for manga {MangaId}, skipping", m.MangaId);
                    continue;
                }

                await publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                {
                    MangaId = m.MangaId,
                    FilePath = m.FilePath,
                    ForceUpdate = true
                });
                queuedCount++;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to queue thumbnail job for manga {MangaId}", m.MangaId);
            }
        }

        logger.LogInformation("Queued {Queued} thumbnail regeneration jobs, cleared {Cleared} stale paths",
            queuedCount, clearedStaleCount);

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.RepairThumbnails,
            Message = $"Queued {queuedCount} thumbnail regeneration jobs ({clearedStaleCount} stale paths cleared)"
        });
    }

    // === Individual Action Queue (from health check results) ===

    /// <summary>
    /// Queues a specific repair action for a single manga or category.
    /// </summary>
    [HttpPost("queue-action")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> QueueRepairAction([FromBody] QueueRepairActionRequest request)
    {
        switch (request.ActionType)
        {
            case RepairActions.DeleteFromDB when request.MangaId.HasValue:
                var deleted = await maintenanceRepository.DeleteMangaAsync(request.MangaId.Value);
                return Ok(new { Success = deleted > 0, Message = deleted > 0 ? "Manga deleted" : "Manga not found" });

            case RepairActions.RegenerateThumbnail when request.MangaId.HasValue:
                var thumbnailManga = await maintenanceRepository.GetMangaByIdAsync(request.MangaId.Value);
                if (thumbnailManga == null)
                    return NotFound(new { Message = "Manga not found" });
                await publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                {
                    MangaId = request.MangaId.Value,
                    FilePath = thumbnailManga.FilePath ?? "",
                    ForceUpdate = true
                });
                return Accepted(new JobQueuedResponse
                {
                    JobType = "RegenerateThumbnail",
                    Message = "Thumbnail regeneration queued"
                });

            case RepairActions.RemoveCategory when request.CategoryId.HasValue:
                var deletedCat = await maintenanceRepository.BulkDeleteCategoriesAsync([request.CategoryId.Value], moveMangaToRoot: true);
                return Ok(new { Success = deletedCat > 0, Message = deletedCat > 0 ? "Category removed" : "Category not found" });

            case RepairActions.FixParentReference when request.CategoryId.HasValue:
                await maintenanceRepository.FixBrokenCategoryParentsAsync();
                return Ok(new { Success = true, Message = "Parent references fixed" });

            default:
                return BadRequest(new { Message = "Invalid action type or missing required ID" });
        }
    }

    // === Bulk Operations ===

    /// <summary>
    /// Bulk deletes multiple manga records.
    /// </summary>
    [HttpDelete("manga/bulk")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> BulkDeleteManga([FromBody] BulkDeleteMangaRequest request)
    {
        if (request.MangaIds == null || request.MangaIds.Count == 0)
        {
            return BadRequest(new { Message = "No manga IDs provided" });
        }

        if (request.MangaIds.Count > 1000)
        {
            return BadRequest(new { Message = "Maximum 1000 manga can be deleted at once" });
        }

        await publishEndpoint.Publish<IBulkDeleteMangaJob>(new
        {
            MangaIds = request.MangaIds,
            DeleteThumbnails = request.DeleteThumbnails
        });

        logger.LogInformation("Queued bulk delete for {Count} manga", request.MangaIds.Count);

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.BulkDeleteManga,
            Message = $"Bulk delete queued for {request.MangaIds.Count} manga"
        });
    }

    /// <summary>
    /// Bulk deletes multiple categories.
    /// </summary>
    [HttpDelete("categories/bulk")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> BulkDeleteCategories([FromBody] BulkDeleteCategoriesRequest request)
    {
        if (request.CategoryIds == null || request.CategoryIds.Count == 0)
        {
            return BadRequest(new { Message = "No category IDs provided" });
        }

        if (request.CategoryIds.Count > 100)
        {
            return BadRequest(new { Message = "Maximum 100 categories can be deleted at once" });
        }

        await publishEndpoint.Publish<IBulkDeleteCategoriesJob>(new
        {
            CategoryIds = request.CategoryIds,
            MoveMangaToRoot = request.MoveMangaToRoot
        });

        logger.LogInformation("Queued bulk delete for {Count} categories", request.CategoryIds.Count);

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.BulkDeleteCategories,
            Message = $"Bulk delete queued for {request.CategoryIds.Count} categories"
        });
    }

    /// <summary>
    /// Gets the status of a pending maintenance job.
    /// </summary>
    [HttpGet("job-status/{jobType}")]
    [ProducesResponseType(typeof(JobStatusResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<JobStatusResponse>> GetJobStatus(string jobType)
    {
        var isRunning = await pendingJobService.IsJobPendingAsync(jobType, jobType.ToLowerInvariant());

        if (isRunning)
        {
            return Ok(new JobStatusResponse
            {
                JobType = jobType,
                IsRunning = true,
                Status = "Running"
            });
        }

        // No active pending job - check historical records for the latest result
        var latestHistory = await jobHistoryService.GetLatestByJobTypeAsync(jobType);

        if (latestHistory != null)
        {
            var status = latestHistory.Status switch
            {
                "Completed" => "Completed",
                "Failed" => "Failed",
                _ => latestHistory.Status
            };

            return Ok(new JobStatusResponse
            {
                JobType = jobType,
                IsRunning = false,
                Status = status,
                LastRunAt = latestHistory.CompletedAt ?? latestHistory.StartedAt
            });
        }

        return Ok(new JobStatusResponse
        {
            JobType = jobType,
            IsRunning = false,
            Status = "NotFound"
        });
    }

    // === Purge Operations (Destructive - require confirmation) ===

    /// <summary>
    /// Purges all thumbnails - deletes files and clears DB paths.
    /// </summary>
    [HttpPost("purge/thumbnails")]
    [ProducesResponseType(typeof(PurgeResultDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PurgeResultDTO>> PurgeThumbnails([FromBody] PurgeConfirmationRequest request)
    {
        if (request.Confirmation != "DELETE")
        {
            return BadRequest(new { Message = "Invalid confirmation. Type 'DELETE' to confirm." });
        }

        var historyId = await jobHistoryService.StartJobAsync("PurgeThumbnails", jobType: "PurgeThumbnails", details: "Admin-initiated thumbnail purge");
        var result = await maintenanceRepository.PurgeAllThumbnailsAsync();
        await jobHistoryService.CompleteJobAsync(historyId, details: $"Deleted {result.FilesDeleted} files, cleared {result.RecordsAffected} DB paths");

        logger.LogWarning("PURGE: Deleted {FileCount} thumbnail files, cleared {DbCount} DB paths",
            result.FilesDeleted, result.RecordsAffected);

        return Ok(result);
    }

    /// <summary>
    /// Queues pruning of orphan thumbnail files from disk that are no longer referenced by any manga record.
    /// </summary>
    [HttpPost("prune/orphan-thumbnails")]
    [ProducesResponseType(typeof(JobQueuedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PruneOrphanThumbnails([FromBody] PurgeConfirmationRequest request)
    {
        if (request.Confirmation != "DELETE")
        {
            return BadRequest(new { Message = "Invalid confirmation. Type 'DELETE' to confirm." });
        }

        var isRunning = await pendingJobService.IsJobPendingAsync(JobTypes.PruneOrphanThumbnails, "orphan-thumbnail-prune");
        if (isRunning)
        {
            return Conflict(new { Message = "Prune orphan thumbnails job is already running" });
        }

        await publishEndpoint.Publish<IPruneOrphanThumbnailsJob>(new { });

        logger.LogInformation("Queued prune orphan thumbnails job");

        return Accepted(new JobQueuedResponse
        {
            JobType = JobTypes.PruneOrphanThumbnails,
            Message = "Prune orphan thumbnails job queued"
        });
    }

    /// <summary>
    /// Purges all manga records from the database. Files on disk are NOT deleted.
    /// </summary>
    [HttpPost("purge/manga")]
    [ProducesResponseType(typeof(PurgeResultDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PurgeResultDTO>> PurgeManga([FromBody] PurgeConfirmationRequest request)
    {
        if (request.Confirmation != "DELETE")
        {
            return BadRequest(new { Message = "Invalid confirmation. Type 'DELETE' to confirm." });
        }

        var historyId = await jobHistoryService.StartJobAsync("PurgeManga", jobType: "PurgeManga", details: "Admin-initiated manga purge");
        var result = await maintenanceRepository.PurgeAllMangaAsync();
        await cacheService.InvalidateCacheAsync();
        await jobHistoryService.CompleteJobAsync(historyId, details: $"Deleted {result.RecordsAffected} manga records");

        logger.LogWarning("PURGE: Deleted {Count} manga records from database", result.RecordsAffected);

        return Ok(result);
    }

    /// <summary>
    /// Purges all categories. Manga are moved to root (no category) first.
    /// </summary>
    [HttpPost("purge/categories")]
    [ProducesResponseType(typeof(PurgeResultDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PurgeResultDTO>> PurgeCategories([FromBody] PurgeConfirmationRequest request)
    {
        if (request.Confirmation != "DELETE")
        {
            return BadRequest(new { Message = "Invalid confirmation. Type 'DELETE' to confirm." });
        }

        var historyId = await jobHistoryService.StartJobAsync("PurgeCategories", jobType: "PurgeCategories", details: "Admin-initiated category purge");
        var result = await maintenanceRepository.PurgeAllCategoriesAsync();
        await cacheService.InvalidateCacheAsync();
        await jobHistoryService.CompleteJobAsync(historyId, details: $"Deleted {result.RecordsAffected} categories");

        logger.LogWarning("PURGE: Deleted {Count} categories", result.RecordsAffected);

        return Ok(result);
    }

    /// <summary>
    /// Purges job history older than specified days (default: all).
    /// </summary>
    [HttpPost("purge/job-history")]
    [ProducesResponseType(typeof(PurgeResultDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PurgeResultDTO>> PurgeJobHistory([FromBody] PurgeJobHistoryRequest request)
    {
        if (request.Confirmation != "DELETE")
        {
            return BadRequest(new { Message = "Invalid confirmation. Type 'DELETE' to confirm." });
        }

        var historyId = await jobHistoryService.StartJobAsync("PurgeJobHistory", jobType: "PurgeJobHistory", details: $"Admin-initiated job history purge (older than {request.OlderThanDays ?? -1} days)");
        var result = await maintenanceRepository.PurgeJobHistoryAsync(request.OlderThanDays);
        await jobHistoryService.CompleteJobAsync(historyId, details: $"Deleted {result.RecordsAffected} job history records");

        logger.LogWarning("PURGE: Deleted {Count} job history records (older than {Days} days)",
            result.RecordsAffected, request.OlderThanDays ?? -1);

        return Ok(result);
    }

    /// <summary>
    /// Full database reset - purges manga, categories, thumbnails, favorites, reading progress, etc.
    /// WARNING: This is a nuclear option!
    /// </summary>
    [HttpPost("purge/full-reset")]
    [ProducesResponseType(typeof(FullResetResultDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<FullResetResultDTO>> FullDatabaseReset([FromBody] PurgeConfirmationRequest request)
    {
        if (request.Confirmation != "RESET ALL DATA")
        {
            return BadRequest(new { Message = "Invalid confirmation. Type 'RESET ALL DATA' to confirm." });
        }

        var historyId = await jobHistoryService.StartJobAsync("FullDatabaseReset", jobType: "FullDatabaseReset", details: "Admin-initiated full database reset");
        var result = await maintenanceRepository.FullDatabaseResetAsync();
        await cacheService.InvalidateCacheAsync();
        await jobHistoryService.CompleteJobAsync(historyId, details: $"Deleted {result.MangaDeleted} manga, {result.CategoriesDeleted} categories, {result.ThumbnailsDeleted} thumbnails, {result.FavoritesDeleted} favorites, {result.ReadingProgressDeleted} reading progress");

        logger.LogWarning("FULL RESET: Deleted {Manga} manga, {Categories} categories, {Thumbnails} thumbnails, {Favorites} favorites, {Progress} reading progress records",
            result.MangaDeleted, result.CategoriesDeleted, result.ThumbnailsDeleted, result.FavoritesDeleted, result.ReadingProgressDeleted);

        return Ok(result);
    }
}

/// <summary>
/// Response when a job is queued.
/// </summary>
public class JobQueuedResponse
{
    public string? JobId { get; set; }
    public string JobType { get; set; } = "";
    public string Message { get; set; } = "";
}

/// <summary>
/// Response for job status check.
/// </summary>
public class JobStatusResponse
{
    public string JobType { get; set; } = "";
    public bool IsRunning { get; set; }
    public string Status { get; set; } = "";
    public DateTime? LastRunAt { get; set; }
}

/// <summary>
/// DTO for manga thumbnail status.
/// </summary>
public class MangaThumbnailStatusDTO
{
    public int MangaId { get; set; }
    public string Title { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string? ThumbnailPath { get; set; }
    public bool HasThumbnail { get; set; }
}

