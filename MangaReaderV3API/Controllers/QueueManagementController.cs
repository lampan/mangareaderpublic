using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Data;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Controllers;

using System.Globalization;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class QueueManagementController(
    AppDbContext context,
    IPendingJobService pendingJobService,
    IPublishEndpoint publishEndpoint,
    ILogger<QueueManagementController> logger) : ControllerBase
{
    private readonly AppDbContext _context = context;
    private readonly IPendingJobService _pendingJobService = pendingJobService;
    private readonly IPublishEndpoint _publishEndpoint = publishEndpoint;
    private readonly ILogger<QueueManagementController> _logger = logger;

    /// <summary>
    /// Gets a list of all pending jobs.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<PendingJobDto>>> GetPendingJobsAsync()
    {
        var jobs = await _context.PendingJobs
            .OrderByDescending(j => j.CreatedAt)
            .ToListAsync();

        return Ok(jobs.ToDto());
    }

    /// <summary>
    /// Purge all stale jobs.
    /// </summary>
    [HttpPost("purge-stale")]
    public async Task<ActionResult> PurgeStaleJobsAsync()
    {
        var staleJobs = await _context.PendingJobs
            .Where(j => j.Status == "Stale")
            .ToListAsync();

        if (staleJobs.Count > 0)
        {
            _context.PendingJobs.RemoveRange(staleJobs);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Purged {Count} stale jobs", staleJobs.Count);
        }

        return Ok(new { staleJobs.Count });
    }

    /// <summary>
    /// Retry a specific job.
    /// </summary>
    [HttpPost("retry/{id}")]
    public async Task<ActionResult> RetryJobAsync(long id)
    {
        var job = await _context.PendingJobs.FindAsync(id);
        if (job == null)
        {
            return this.ApiNotFound($"Job with ID {id} not found");
        }

        // Logic to re-queue based on JobType
        if (job.JobType == JobTypes.ProcessMangaFile)
        {
            await _publishEndpoint.Publish<IProcessMangaFileJob>(new
            {
                FilePath = job.ReferenceId,
                ForceUpdate = true,
                ScanRootPath = string.Empty
            });
        }
        else if (job.JobType == JobTypes.ProcessMangaThumbnail || job.JobType == JobTypes.ProcessMangaMetadata)
        {
            if (!int.TryParse(job.ReferenceId, out int mangaId))
            {
                return this.ApiBadRequest($"Invalid MangaId in ReferenceId: {job.ReferenceId}");
            }

            var manga = await _context.Mangas.FindAsync(mangaId);
            if (manga == null)
            {
                return this.ApiBadRequest($"Manga with ID {mangaId} not found for retry.");
            }

            if (job.JobType == JobTypes.ProcessMangaThumbnail)
            {
                await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                {
                    MangaId = mangaId,
                    manga.FilePath,
                    ForceUpdate = true
                });
            }
            else
            {
                await _publishEndpoint.Publish<IProcessMangaMetadataJob>(new
                {
                    MangaId = mangaId,
                    manga.FilePath,
                    ForceUpdate = true
                });
            }
        }
        // Maintenance job types - retry with safe defaults
        else if (job.JobType == JobTypes.RunHealthCheck)
        {
            await _publishEndpoint.Publish<IRunHealthCheckJob>(new
            {
                DirectoryPath = (string?)null,
                AutoRepair = false
            });
        }
        else if (job.JobType == JobTypes.CleanOrphanedManga)
        {
            await _publishEndpoint.Publish<ICleanOrphanedMangaJob>(new
            {
                DryRun = false,
                BatchSize = 100
            });
        }
        else if (job.JobType == JobTypes.RepairCategories)
        {
            await _publishEndpoint.Publish<IRepairCategoriesJob>(new
            {
                UpdateTimestamps = true,
                FixBrokenReferences = true,
                RemoveEmpty = false  // Safe default - don't delete categories on retry
            });
        }
        else
        {
            return this.ApiBadRequest($"Unsupported job type for retry: {job.JobType}");
        }

        // Update status to Queued
        job.Status = "Queued";
        job.LastUpdated = DateTimeOffset.UtcNow;
        job.RetryCount++;
        await _context.SaveChangesAsync();

        return Ok();
    }

    /// <summary>
    /// Cancel (delete) a pending job.
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<ActionResult> CancelJobAsync(long id)
    {
        var job = await _context.PendingJobs.FindAsync(id);
        if (job == null)
        {
            return this.ApiNotFound($"Job with ID {id} not found");
        }

        _context.PendingJobs.Remove(job);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Cancelled pending job {Id} ({JobType}/{ReferenceId})", id, job.JobType, job.ReferenceId);

        return Ok();
    }

    /// <summary>
    /// Finds manga with stale or missing thumbnails (ThumbnailPath set but file doesn't exist).
    /// </summary>
    [HttpGet("stale-thumbnails")]
    public async Task<ActionResult> GetStaleThumbnailsAsync([FromQuery] int limit = 100)
    {
        var mangaWithThumbnails = await _context.Mangas
            .Where(m => m.ThumbnailPath != null && m.ThumbnailPath != "")
            .Take(limit * 2) // Get more to filter
            .Select(m => new { m.MangaId, m.Title, m.ThumbnailPath, m.FilePath })
            .ToListAsync();

        var staleResults = mangaWithThumbnails
            .Where(m => !System.IO.File.Exists(m.ThumbnailPath))
            .Take(limit)
            .ToList();

        var mangaWithoutThumbnails = await _context.Mangas
            .Where(m => m.ThumbnailPath == null || m.ThumbnailPath == "")
            .Take(limit)
            .Select(m => new { m.MangaId, m.Title, m.FilePath })
            .ToListAsync();

        return Ok(new
        {
            StaleThumbnails = staleResults,
            StaleThumbnailsCount = staleResults.Count,
            MissingThumbnails = mangaWithoutThumbnails,
            MissingThumbnailsCount = mangaWithoutThumbnails.Count
        });
    }

    /// <summary>
    /// Queue thumbnail generation for all manga with stale or missing thumbnails.
    /// </summary>
    [HttpPost("regenerate-stale-thumbnails")]
    public async Task<ActionResult> RegenerateStaleThumbnailsAsync([FromQuery] int limit = 100)
    {
        // Find manga with stale thumbnails (path set but file missing)
        var mangaWithThumbnails = await _context.Mangas
            .Where(m => m.ThumbnailPath != null && m.ThumbnailPath != "")
            .Take(limit * 2)
            .ToListAsync();

        var staleManga = mangaWithThumbnails
            .Where(m => !System.IO.File.Exists(m.ThumbnailPath))
            .Take(limit)
            .ToList();

        // Find manga without any thumbnail
        var mangaWithoutThumbnails = await _context.Mangas
            .Where(m => m.ThumbnailPath == null || m.ThumbnailPath == "")
            .Take(limit)
            .ToListAsync();

        var allMangaToProcess = staleManga.Concat(mangaWithoutThumbnails).ToList();
        int queued = 0;

        foreach (var manga in allMangaToProcess)
        {
            try
            {
                // Clear stale thumbnail path
                if (!string.IsNullOrEmpty(manga.ThumbnailPath) && !System.IO.File.Exists(manga.ThumbnailPath))
                {
                    manga.ThumbnailPath = null;
                    manga.ThumbnailLastModified = null;
                }

                if (!await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, manga.MangaId.ToString(CultureInfo.InvariantCulture)))
                    continue;
                await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                {
                    manga.MangaId,
                    manga.FilePath,
                    ForceUpdate = true
                });
                queued++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to queue thumbnail for MangaId: {MangaId}", manga.MangaId);
            }
        }

        await _context.SaveChangesAsync();

        return Ok(new
        {
            ProcessedStale = staleManga.Count,
            ProcessedMissing = mangaWithoutThumbnails.Count,
            TotalQueued = queued
        });
    }
}
