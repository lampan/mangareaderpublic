using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MangaReaderAPI.Services;

/// <summary>
/// Database-backed service for tracking pending jobs to prevent duplicate queuing.
/// Uses PendingJobs table with unique constraints.
/// </summary>
public class PendingJobService : IPendingJobService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PendingJobService> _logger;

    public PendingJobService(
        IServiceScopeFactory scopeFactory,
        ILogger<PendingJobService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<bool> TryAddPendingJobAsync(string jobType, string identifier, TimeSpan? ttl = null)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Check existence first to avoid exception noise in logs
        // We still keep the try-catch for concurrency safety (race condition on insert)
        if (await context.PendingJobs.AnyAsync(j => j.JobType == jobType && j.ReferenceId == identifier))
        {
            return false;
        }

        try
        {
            var job = new PendingJob
            {
                JobType = jobType,
                ReferenceId = identifier,
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow,
                LastUpdated = DateTimeOffset.UtcNow
            };

            context.PendingJobs.Add(job);
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            // Unique constraint violation means job exists (race condition)
            _logger.LogDebug("Job already pending (DB): {JobType}/{Identifier}", jobType, identifier);
            return false;
        }
        catch (DbUpdateException)
        {
            // Non-unique-violation DB errors should propagate
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding pending job to DB: {JobType}/{Identifier}", jobType, identifier);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task RemovePendingJobAsync(string jobType, string identifier)
    {
        try
        {
            _logger.LogInformation("Entering RemovePendingJobAsync for {JobType}/{Identifier}", jobType, identifier);

            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Efficient delete by key if possible, but we need ID or composite lookup
            var job = await context.PendingJobs
                .FirstOrDefaultAsync(j => j.JobType == jobType && j.ReferenceId == identifier);

            if (job != null)
            {
                context.PendingJobs.Remove(job);
                await context.SaveChangesAsync();
                _logger.LogInformation("Successfully removed pending job (DB): {JobType}/{Identifier}", jobType, identifier);
            }
            else
            {
                _logger.LogWarning("Attempted to remove non-existent pending job (DB): {JobType}/{Identifier}", jobType, identifier);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing pending job from DB: {JobType}/{Identifier}", jobType, identifier);
            throw; // Propagate so callers know removal failed
        }
    }

    /// <inheritdoc />
    public async Task<bool> IsJobPendingAsync(string jobType, string identifier)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.PendingJobs
            .AnyAsync(j => j.JobType == jobType && j.ReferenceId == identifier);
    }

    // New methods for resilient management will be added via interface extension or direct usage in new controller
    public async Task<bool> StartJobAsync(string jobType, string identifier)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var job = await context.PendingJobs
                .FirstOrDefaultAsync(j => j.JobType == jobType && j.ReferenceId == identifier);

            if (job == null) return false; // Job was cancelled/deleted

            job.Status = "Running";
            job.LastUpdated = DateTimeOffset.UtcNow;

            try
            {
                await context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _logger.LogWarning("Concurrency conflict starting job {JobType}/{Identifier} — another process updated it first", jobType, identifier);
                return false;
            }

            return true;
        }
        catch (ObjectDisposedException)
        {
            // Application is shutting down, ignore
            _logger.LogDebug("PendingJobService.StartJobAsync: Service provider disposed, skipping job status update.");
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error starting pending job: {JobType}/{Identifier}", jobType, identifier);
            return false;
        }
    }

    public async Task BulkAddPendingJobsAsync(string jobType, IEnumerable<string> identifiers)
    {
        try
        {
            var idList = identifiers.ToList();
            if (idList.Count == 0) return;

            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Get existing jobs in this batch to avoid duplicates
            var existingIds = await context.PendingJobs
                .Where(j => j.JobType == jobType && idList.Contains(j.ReferenceId))
                .Select(j => j.ReferenceId)
                .ToListAsync();

            var newIds = idList.Except(existingIds).Distinct();
            var now = DateTimeOffset.UtcNow;

            foreach (var id in newIds)
            {
                context.PendingJobs.Add(new PendingJob
                {
                    JobType = jobType,
                    ReferenceId = id,
                    Status = "Queued",
                    CreatedAt = now,
                    LastUpdated = now
                });
            }

            if (context.ChangeTracker.HasChanges())
            {
                await context.SaveChangesAsync();
                _logger.LogInformation("Bulk added {Count} pending jobs to DB for {JobType}", idList.Count - existingIds.Count, jobType);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error bulk adding pending jobs to DB for {JobType}", jobType);
        }
    }

    public async Task FailJobAsync(string jobType, string identifier, string reason)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var job = await context.PendingJobs
                .FirstOrDefaultAsync(j => j.JobType == jobType && j.ReferenceId == identifier);

            if (job != null)
            {
                job.Status = "Stale"; // Mark as Stale so user can retry
                job.LastUpdated = DateTimeOffset.UtcNow;

                try
                {
                    await context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    _logger.LogWarning("Concurrency conflict failing job {JobType}/{Identifier} — another process updated it first", jobType, identifier);
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // Application is shutting down, ignore
            _logger.LogDebug("PendingJobService.FailJobAsync: Service provider disposed, skipping job failure update.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error failing pending job: {JobType}/{Identifier}", jobType, identifier);
        }
    }

    /// <summary>
    /// Marks jobs as stale if they've been running longer than the specified timeout.
    /// This handles cases where consumers crash without properly completing jobs.
    /// </summary>
    public async Task<int> MarkStaleJobsAsync(TimeSpan timeout)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var cutoff = DateTimeOffset.UtcNow - timeout;
            var now = DateTimeOffset.UtcNow;

            // Bulk update directly in DB — no need to load entities into memory
            var count = await context.PendingJobs
                .Where(j => j.Status == "Running" && j.LastUpdated < cutoff)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.Status, "Stale")
                    .SetProperty(j => j.LastUpdated, now));

            if (count > 0)
            {
                _logger.LogWarning("Marked {Count} stale jobs (running > {Timeout})", count, timeout);
            }

            return count;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error marking stale jobs");
            return 0;
        }
    }
}