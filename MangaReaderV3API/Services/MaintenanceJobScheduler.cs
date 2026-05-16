using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;

namespace MangaReaderAPI.Services;

/// <summary>
/// Service for scheduling maintenance jobs via Hangfire.
/// </summary>
public interface IMaintenanceJobScheduler
{
    /// <summary>
    /// Runs the scheduled weekly health check.
    /// </summary>
    Task RunScheduledHealthCheck();

    /// <summary>
    /// Runs the scheduled daily orphan check.
    /// </summary>
    Task RunScheduledOrphanCheck();
}

/// <summary>
/// Implementation of maintenance job scheduler.
/// Publishes maintenance jobs to MassTransit queues from Hangfire recurring jobs.
/// </summary>
public class MaintenanceJobScheduler(
    IPublishEndpoint publishEndpoint,
    IJobHistoryService jobHistoryService,
    ILogger<MaintenanceJobScheduler> logger) : IMaintenanceJobScheduler
{
    public async Task RunScheduledHealthCheck()
    {
        logger.LogInformation("Starting scheduled weekly health check");

        try
        {
            var historyId = await jobHistoryService.StartJobAsync(
                "ScheduledHealthCheck",
                jobType: JobTypes.RunHealthCheck,
                referenceId: "Scheduled",
                details: "Weekly scheduled health check");

            await publishEndpoint.Publish<IRunHealthCheckJob>(new
            {
                DirectoryPath = (string?)null, // Check all directories
                AutoRepair = false // Report only, don't auto-repair
            });

            await jobHistoryService.CompleteJobAsync(historyId);

            logger.LogInformation("Scheduled health check job published successfully");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to run scheduled health check");
            throw;
        }
    }

    public async Task RunScheduledOrphanCheck()
    {
        logger.LogInformation("Starting scheduled daily orphan check");

        try
        {
            var historyId = await jobHistoryService.StartJobAsync(
                "ScheduledOrphanCheck",
                jobType: JobTypes.CleanOrphanedManga,
                referenceId: "Scheduled",
                details: "Daily scheduled orphan check (dry run)");

            // First do a dry run to log orphaned records
            await publishEndpoint.Publish<ICleanOrphanedMangaJob>(new
            {
                DryRun = true, // Preview only, admin can manually trigger cleanup
                BatchSize = 500
            });

            await jobHistoryService.CompleteJobAsync(historyId);

            logger.LogInformation("Scheduled orphan check job published successfully");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to run scheduled orphan check");
            throw;
        }
    }
}
