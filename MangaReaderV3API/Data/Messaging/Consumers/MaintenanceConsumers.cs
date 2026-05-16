using MassTransit;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Hubs;
using Microsoft.AspNetCore.SignalR;
using System.Text.Json;

namespace MangaReaderAPI.Data.Messaging.Consumers;

/// <summary>
/// Handles file deletion events - detects moves via FileHash and updates records accordingly.
/// If the file was truly deleted, removes the manga from the database.
/// If the file was moved (same hash exists), updates the FilePath.
/// </summary>
public class ProcessFileDeletedConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<ProcessFileDeletedConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService) : IConsumer<IProcessFileDeletedJob>
{
    public async Task Consume(ConsumeContext<IProcessFileDeletedJob> context)
    {
        var filePath = context.Message.FilePath;
        var jobId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        logger.LogInformation("Processing file deletion for {FilePath}", filePath);

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "ProcessFileDeleted",
                jobId: jobId,
                jobType: JobTypes.ProcessFileDeleted,
                referenceId: filePath);

            await pendingJobService.StartJobAsync(JobTypes.ProcessFileDeleted, jobId);

            // Find the manga by file path
            var manga = await maintenanceRepository.GetMangaByFilePathAsync(filePath);

            if (manga == null)
            {
                logger.LogInformation("No manga found for deleted file {FilePath}, nothing to do", filePath);
                await jobHistoryService.CompleteJobAsync(historyId);
                await pendingJobService.RemovePendingJobAsync(JobTypes.ProcessFileDeleted, jobId);
                return;
            }

            var fileHash = manga.FileHash;

            // Wait briefly to allow FileSystemWatcher to fire Created event for moves
            await Task.Delay(2000);

            // Check if this was a move (file exists elsewhere with same hash)
            if (!string.IsNullOrEmpty(fileHash))
            {
                // Look for files with same hash but different path
                var movedManga = await maintenanceRepository.FindMovedMangaAsync(fileHash, filePath);

                if (movedManga != null && !string.IsNullOrEmpty(movedManga.FilePath) && File.Exists(movedManga.FilePath))
                {
                    // This is a move - the file was already processed at new location
                    logger.LogInformation("Detected file move: {OldPath} -> {NewPath}",
                        filePath, movedManga.FilePath);

                    // The old record should be deleted since new location already has a record
                    await maintenanceRepository.DeleteMangaAsync(manga.MangaId, deleteThumbnail: false);

                    await jobHistoryService.UpdateJobDetailsAsync(historyId,
                        details: $"Detected duplicate from move, deleted old record. Kept record at: {movedManga.FilePath}");
                    await jobHistoryService.CompleteJobAsync(historyId);
                    await pendingJobService.RemovePendingJobAsync(JobTypes.ProcessFileDeleted, jobId);

                    await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                    {
                        JobType = JobTypes.ProcessFileDeleted,
                        Status = "completed",
                        Message = $"File moved: {Path.GetFileName(filePath)}"
                    });
                    return;
                }

                // Check if the same file now exists at a different location (scanned under new path)
                // by looking for any file with the same hash
                var existingWithHash = await maintenanceRepository.GetMangaByFileHashAsync(fileHash);
                if (existingWithHash != null && existingWithHash.MangaId != manga.MangaId &&
                    !string.IsNullOrEmpty(existingWithHash.FilePath) && File.Exists(existingWithHash.FilePath))
                {
                    // File was moved and already scanned at new location
                    logger.LogInformation("File {OldPath} was moved to {NewPath}, deleting old record",
                        filePath, existingWithHash.FilePath);

                    await maintenanceRepository.DeleteMangaAsync(manga.MangaId, deleteThumbnail: false);

                    await jobHistoryService.UpdateJobDetailsAsync(historyId,
                        details: $"File moved to: {existingWithHash.FilePath}");
                    await jobHistoryService.CompleteJobAsync(historyId);
                    await pendingJobService.RemovePendingJobAsync(JobTypes.ProcessFileDeleted, jobId);

                    await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                    {
                        JobType = JobTypes.ProcessFileDeleted,
                        Status = "completed",
                        Message = $"File moved: {Path.GetFileName(filePath)}"
                    });
                    return;
                }
            }

            // File was truly deleted - remove from database
            logger.LogInformation("File truly deleted, removing manga {MangaId} ({Title}) from database",
                manga.MangaId, manga.Title);

            await maintenanceRepository.DeleteMangaAsync(manga.MangaId, deleteThumbnail: true);

            await jobHistoryService.UpdateJobDetailsAsync(historyId,
                details: $"Deleted manga: {manga.Title}");
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.ProcessFileDeleted, jobId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.ProcessFileDeleted,
                Status = "completed",
                Message = $"Removed deleted file: {manga.Title}"
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error processing file deletion for {FilePath}", filePath);

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.ProcessFileDeleted, jobId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.ProcessFileDeleted,
                Status = "failed",
                Message = ex.Message
            });

            throw;
        }
    }
}

/// <summary>
/// Runs a comprehensive health check on manga records and categories.
/// Detects missing files, missing thumbnails, corrupt archives, empty categories, and broken parent references.
/// </summary>
public class RunHealthCheckConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<RunHealthCheckConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService,
    IPublishEndpoint publishEndpoint) : IConsumer<IRunHealthCheckJob>
{
    // Fixed reference ID for singleton job tracking
    private const string JobReferenceId = "health-check";

    public async Task Consume(ConsumeContext<IRunHealthCheckJob> context)
    {
        var message = context.Message;
        var messageId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        // Create pending job - if already exists, skip (prevents duplicates from race conditions)
        if (!await pendingJobService.TryAddPendingJobAsync(JobTypes.RunHealthCheck, JobReferenceId))
        {
            logger.LogWarning("Health check job already running, skipping duplicate");
            return;
        }

        logger.LogInformation("Starting health check. Directory: {Directory}, AutoRepair: {AutoRepair}",
            message.DirectoryPath ?? "ALL", message.AutoRepair);

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "RunHealthCheck",
                jobId: messageId,
                jobType: JobTypes.RunHealthCheck,
                referenceId: message.DirectoryPath ?? "ALL");

            await pendingJobService.StartJobAsync(JobTypes.RunHealthCheck, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.RunHealthCheck,
                Percent = 0,
                Status = "running",
                Message = "Starting health check..."
            });

            var result = await maintenanceRepository.RunHealthCheckAsync(message.DirectoryPath);

            // If auto-repair is enabled, queue repair jobs for fixable issues
            if (message.AutoRepair)
            {
                var repairedCount = 0;
                foreach (var issue in result.Issues.Where(i => i.CanAutoRepair && !i.WasRepaired))
                {
                    try
                    {
                        switch (issue.SuggestedAction)
                        {
                            case RepairActions.DeleteFromDB when issue.MangaId.HasValue:
                                await maintenanceRepository.DeleteMangaAsync(issue.MangaId.Value);
                                issue.WasRepaired = true;
                                repairedCount++;
                                break;

                            case RepairActions.RegenerateThumbnail when issue.MangaId.HasValue:
                                var thumbnailManga = await maintenanceRepository.GetMangaByIdAsync(issue.MangaId.Value);
                                if (thumbnailManga != null)
                                {
                                    await publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                                    {
                                        MangaId = issue.MangaId.Value,
                                        FilePath = thumbnailManga.FilePath ?? "",
                                        ForceUpdate = true
                                    });
                                }
                                issue.WasRepaired = true;
                                repairedCount++;
                                break;

                            case RepairActions.RemoveCategory when issue.CategoryId.HasValue:
                                await maintenanceRepository.BulkDeleteCategoriesAsync([issue.CategoryId.Value], moveMangaToRoot: true);
                                issue.WasRepaired = true;
                                repairedCount++;
                                break;

                            case RepairActions.FixParentReference when issue.CategoryId.HasValue:
                                // Fix is done in bulk, mark as repaired
                                issue.WasRepaired = true;
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Failed to auto-repair issue: {IssueType} for {Id}",
                            issue.IssueType, issue.MangaId ?? issue.CategoryId);
                    }

                    await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                    {
                        JobType = JobTypes.RunHealthCheck,
                        Percent = 50 + (repairedCount * 50 / Math.Max(1, result.Issues.Count(i => i.CanAutoRepair))),
                        Status = "repairing",
                        Message = $"Repaired {repairedCount} issues..."
                    });
                }

                // Fix all broken parent references at once
                if (result.Issues.Any(i => i.IssueType == HealthIssueTypes.BrokenParent))
                {
                    await maintenanceRepository.FixBrokenCategoryParentsAsync();
                }

                result.RepairedCount = repairedCount;
            }

            var details = JsonSerializer.Serialize(new
            {
                result.TotalChecked,
                result.HealthyCount,
                result.IssueCount,
                result.RepairedCount,
                IssuesByType = result.Issues.GroupBy(i => i.IssueType).ToDictionary(g => g.Key, g => g.Count())
            });

            await jobHistoryService.UpdateJobDetailsAsync(historyId, details: details);
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.RunHealthCheck, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.RunHealthCheck,
                Success = true,
                Result = result
            });

            logger.LogInformation("Health check completed. Checked: {Checked}, Issues: {Issues}, Repaired: {Repaired}",
                result.TotalChecked, result.IssueCount, result.RepairedCount);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error running health check");

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.RunHealthCheck, JobReferenceId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.RunHealthCheck,
                Success = false,
                Message = ex.Message
            });

            throw;
        }
    }
}

/// <summary>
/// Cleans up orphaned manga records where the source file no longer exists.
/// </summary>
public class CleanOrphanedMangaConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<CleanOrphanedMangaConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService) : IConsumer<ICleanOrphanedMangaJob>
{
    // Fixed reference ID for singleton job tracking
    private const string JobReferenceId = "orphan-cleanup";

    public async Task Consume(ConsumeContext<ICleanOrphanedMangaJob> context)
    {
        var message = context.Message;
        var messageId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        // Create pending job - if already exists, skip (prevents duplicates from race conditions)
        if (!await pendingJobService.TryAddPendingJobAsync(JobTypes.CleanOrphanedManga, JobReferenceId))
        {
            logger.LogWarning("Orphan cleanup job already running, skipping duplicate");
            return;
        }

        logger.LogInformation("Starting orphan cleanup. DryRun: {DryRun}, BatchSize: {BatchSize}",
            message.DryRun, message.BatchSize);

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "CleanOrphanedManga",
                jobId: messageId,
                jobType: JobTypes.CleanOrphanedManga,
                referenceId: message.DryRun ? "DryRun" : "Cleanup");

            await pendingJobService.StartJobAsync(JobTypes.CleanOrphanedManga, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.CleanOrphanedManga,
                Percent = 0,
                Status = "running",
                Message = "Finding orphaned records..."
            });

            var orphans = await maintenanceRepository.FindOrphanedMangaAsync(message.BatchSize);

            var result = new OrphanCleanupResultDTO
            {
                OrphanedCount = orphans.Count,
                IsDryRun = message.DryRun,
                Records = orphans
            };

            if (!message.DryRun && orphans.Count > 0)
            {
                await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                {
                    JobType = JobTypes.CleanOrphanedManga,
                    Percent = 50,
                    Status = "running",
                    Message = $"Deleting {orphans.Count} orphaned records..."
                });

                var mangaIds = orphans.Select(o => o.MangaId).ToList();
                result.DeletedCount = await maintenanceRepository.DeleteOrphanedMangaAsync(mangaIds);
            }

            var details = JsonSerializer.Serialize(new
            {
                result.OrphanedCount,
                result.DeletedCount,
                result.IsDryRun
            });

            await jobHistoryService.UpdateJobDetailsAsync(historyId, details: details);
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.CleanOrphanedManga, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.CleanOrphanedManga,
                Success = true,
                Result = result
            });

            logger.LogInformation("Orphan cleanup completed. Found: {Found}, Deleted: {Deleted}, DryRun: {DryRun}",
                result.OrphanedCount, result.DeletedCount, message.DryRun);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error cleaning orphaned manga");

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.CleanOrphanedManga, JobReferenceId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.CleanOrphanedManga,
                Success = false,
                Message = ex.Message
            });

            throw;
        }
    }
}

/// <summary>
/// Repairs category issues including timestamps, broken parent references, and empty categories.
/// </summary>
public class RepairCategoriesConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<RepairCategoriesConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService) : IConsumer<IRepairCategoriesJob>
{
    // Fixed reference ID for singleton job tracking
    private const string JobReferenceId = "category-repair";

    public async Task Consume(ConsumeContext<IRepairCategoriesJob> context)
    {
        var message = context.Message;
        var messageId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        // Create pending job - if already exists, skip (prevents duplicates from race conditions)
        if (!await pendingJobService.TryAddPendingJobAsync(JobTypes.RepairCategories, JobReferenceId))
        {
            logger.LogWarning("Category repair job already running, skipping duplicate");
            return;
        }

        logger.LogInformation("Starting category repair. UpdateTimestamps: {UpdateTimestamps}, FixBrokenReferences: {FixBroken}, RemoveEmpty: {RemoveEmpty}",
            message.UpdateTimestamps, message.FixBrokenReferences, message.RemoveEmpty);

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "RepairCategories",
                jobId: messageId,
                jobType: JobTypes.RepairCategories);

            await pendingJobService.StartJobAsync(JobTypes.RepairCategories, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.RepairCategories,
                Percent = 0,
                Status = "running",
                Message = "Starting category repair..."
            });

            var result = new CategoryRepairResultDTO
            {
                AffectedCategories = []
            };

            if (message.UpdateTimestamps)
            {
                await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                {
                    JobType = JobTypes.RepairCategories,
                    Percent = 25,
                    Status = "running",
                    Message = "Updating category timestamps..."
                });

                result.TimestampsUpdated = await maintenanceRepository.UpdateCategoryTimestampsFromMangaAsync();
            }

            if (message.FixBrokenReferences)
            {
                await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                {
                    JobType = JobTypes.RepairCategories,
                    Percent = 50,
                    Status = "running",
                    Message = "Fixing broken parent references..."
                });

                result.BrokenReferencesFixed = await maintenanceRepository.FixBrokenCategoryParentsAsync();
            }

            if (message.RemoveEmpty)
            {
                await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
                {
                    JobType = JobTypes.RepairCategories,
                    Percent = 75,
                    Status = "running",
                    Message = "Removing empty categories..."
                });

                result.EmptyCategoriesRemoved = await maintenanceRepository.DeleteEmptyCategoriesAsync();
            }

            var details = JsonSerializer.Serialize(result);

            await jobHistoryService.UpdateJobDetailsAsync(historyId, details: details);
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.RepairCategories, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.RepairCategories,
                Success = true,
                Result = result
            });

            logger.LogInformation("Category repair completed. Timestamps: {Timestamps}, BrokenRefs: {BrokenRefs}, EmptyRemoved: {Empty}",
                result.TimestampsUpdated, result.BrokenReferencesFixed, result.EmptyCategoriesRemoved);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error repairing categories");

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.RepairCategories, JobReferenceId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.RepairCategories,
                Success = false,
                Message = ex.Message
            });

            throw;
        }
    }
}

/// <summary>
/// Prunes orphan thumbnail files from disk that are no longer referenced by manga records.
/// </summary>
public class PruneOrphanThumbnailsConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<PruneOrphanThumbnailsConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService) : IConsumer<IPruneOrphanThumbnailsJob>
{
    private const string JobReferenceId = "orphan-thumbnail-prune";

    public async Task Consume(ConsumeContext<IPruneOrphanThumbnailsJob> context)
    {
        var messageId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        if (!await pendingJobService.TryAddPendingJobAsync(JobTypes.PruneOrphanThumbnails, JobReferenceId))
        {
            logger.LogWarning("Prune orphan thumbnails job already running, skipping duplicate");
            return;
        }

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "PruneOrphanThumbnails",
                jobId: messageId,
                jobType: JobTypes.PruneOrphanThumbnails,
                referenceId: JobReferenceId);

            await pendingJobService.StartJobAsync(JobTypes.PruneOrphanThumbnails, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.PruneOrphanThumbnails,
                Percent = 10,
                Status = "running",
                Message = "Pruning orphan thumbnail files..."
            });

            var result = await maintenanceRepository.PruneOrphanThumbnailFilesAsync();

            var details = JsonSerializer.Serialize(new
            {
                result.FilesDeleted,
                result.RecordsAffected,
                result.Message
            });

            await jobHistoryService.UpdateJobDetailsAsync(historyId, details: details);
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.PruneOrphanThumbnails, JobReferenceId);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.PruneOrphanThumbnails,
                Success = true,
                Result = result
            });

            logger.LogInformation("Prune orphan thumbnails completed. Deleted {FilesDeleted} files", result.FilesDeleted);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error pruning orphan thumbnails");

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.PruneOrphanThumbnails, JobReferenceId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.PruneOrphanThumbnails,
                Success = false,
                Message = ex.Message
            });

            throw;
        }
    }
}

/// <summary>
/// Bulk deletes multiple manga records.
/// </summary>
public class BulkDeleteMangaConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<BulkDeleteMangaConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService) : IConsumer<IBulkDeleteMangaJob>
{
    public async Task Consume(ConsumeContext<IBulkDeleteMangaJob> context)
    {
        var message = context.Message;
        var jobId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        logger.LogInformation("Starting bulk delete for {Count} manga", message.MangaIds.Count);

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "BulkDeleteManga",
                jobId: jobId,
                jobType: JobTypes.BulkDeleteManga,
                referenceId: $"{message.MangaIds.Count} manga");

            await pendingJobService.StartJobAsync(JobTypes.BulkDeleteManga, jobId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.BulkDeleteManga,
                Percent = 0,
                Status = "running",
                Message = $"Deleting {message.MangaIds.Count} manga..."
            });

            var deletedCount = await maintenanceRepository.BulkDeleteMangaAsync(
                message.MangaIds,
                message.DeleteThumbnails);

            await jobHistoryService.UpdateJobDetailsAsync(historyId,
                details: $"Deleted {deletedCount} of {message.MangaIds.Count} manga");
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.BulkDeleteManga, jobId);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.BulkDeleteManga,
                Success = true,
                DeletedCount = deletedCount,
                RequestedCount = message.MangaIds.Count
            });

            logger.LogInformation("Bulk delete completed. Deleted: {Deleted} of {Requested}",
                deletedCount, message.MangaIds.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error during bulk delete");

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.BulkDeleteManga, jobId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.BulkDeleteManga,
                Success = false,
                Message = ex.Message
            });

            throw;
        }
    }
}

/// <summary>
/// Bulk deletes multiple categories.
/// </summary>
public class BulkDeleteCategoriesConsumer(
    IMaintenanceRepository maintenanceRepository,
    ILogger<BulkDeleteCategoriesConsumer> logger,
    IHubContext<NotificationHub> hubContext,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService) : IConsumer<IBulkDeleteCategoriesJob>
{
    public async Task Consume(ConsumeContext<IBulkDeleteCategoriesJob> context)
    {
        var message = context.Message;
        var jobId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();

        logger.LogInformation("Starting bulk delete for {Count} categories, MoveMangaToRoot: {MoveToRoot}",
            message.CategoryIds.Count, message.MoveMangaToRoot);

        long historyId = 0;
        try
        {
            historyId = await jobHistoryService.StartJobAsync(
                "BulkDeleteCategories",
                jobId: jobId,
                jobType: JobTypes.BulkDeleteCategories,
                referenceId: $"{message.CategoryIds.Count} categories");

            await pendingJobService.StartJobAsync(JobTypes.BulkDeleteCategories, jobId);

            await hubContext.Clients.All.SendAsync("MaintenanceProgress", new
            {
                JobType = JobTypes.BulkDeleteCategories,
                Percent = 0,
                Status = "running",
                Message = $"Deleting {message.CategoryIds.Count} categories..."
            });

            var deletedCount = await maintenanceRepository.BulkDeleteCategoriesAsync(
                message.CategoryIds,
                message.MoveMangaToRoot);

            await jobHistoryService.UpdateJobDetailsAsync(historyId,
                details: $"Deleted {deletedCount} of {message.CategoryIds.Count} categories");
            await jobHistoryService.CompleteJobAsync(historyId);
            await pendingJobService.RemovePendingJobAsync(JobTypes.BulkDeleteCategories, jobId);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.BulkDeleteCategories,
                Success = true,
                DeletedCount = deletedCount,
                RequestedCount = message.CategoryIds.Count
            });

            logger.LogInformation("Bulk category delete completed. Deleted: {Deleted} of {Requested}",
                deletedCount, message.CategoryIds.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error during bulk category delete");

            if (historyId > 0)
                await jobHistoryService.FailJobAsync(historyId, ex.Message);

            await pendingJobService.FailJobAsync(JobTypes.BulkDeleteCategories, jobId, ex.Message);

            await hubContext.Clients.All.SendAsync("MaintenanceCompleted", new
            {
                JobType = JobTypes.BulkDeleteCategories,
                Success = false,
                Message = ex.Message
            });

            throw;
        }
    }
}
