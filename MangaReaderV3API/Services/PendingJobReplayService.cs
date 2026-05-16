using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Services;

/// <summary>
/// Replays orphaned queued pending jobs on startup after broker/app restarts.
/// This helps self-heal "PendingJobs is full, queue is empty" scenarios.
/// </summary>
public class PendingJobReplayService(
    IServiceScopeFactory scopeFactory,
    IBus bus,
    IConfiguration configuration,
    ILogger<PendingJobReplayService> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly IBus _bus = bus;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<PendingJobReplayService> _logger = logger;

    private static readonly string[] ReplayableJobTypes =
    [
        JobTypes.ProcessMangaFile,
        JobTypes.ProcessMangaThumbnail,
        JobTypes.ProcessMangaMetadata
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = _configuration.GetValue("PendingReplay:Enabled", true);
        if (!enabled)
        {
            _logger.LogInformation("Pending job replay is disabled");
            return;
        }

        var startupDelaySeconds = Math.Max(0, _configuration.GetValue("PendingReplay:StartupDelaySeconds", 20));
        var batchSize = Math.Clamp(_configuration.GetValue("PendingReplay:BatchSize", 500), 50, 5000);
        var minQueuedAgeSeconds = Math.Max(0, _configuration.GetValue("PendingReplay:MinQueuedAgeSeconds", 300));
        var completedLookbackHours = Math.Clamp(_configuration.GetValue("PendingReplay:CompletedLookbackHours", 24), 1, 168);

        if (startupDelaySeconds > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(startupDelaySeconds), stoppingToken);
        }

        var replayBefore = DateTimeOffset.UtcNow.AddSeconds(-minQueuedAgeSeconds);
        var completedSince = DateTime.UtcNow.AddHours(-completedLookbackHours);

        var totalPublished = 0;
        var totalRemovedCompleted = 0;
        var totalMarkedStale = 0;
        var totalScanned = 0;

        _logger.LogInformation(
            "Starting pending job replay (batch: {BatchSize}, min-age: {MinAgeSeconds}s, history-lookback: {LookbackHours}h)",
            batchSize, minQueuedAgeSeconds, completedLookbackHours);

        while (!stoppingToken.IsCancellationRequested)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var batch = await db.PendingJobs
                .AsNoTracking()
                .Where(j => j.Status == "Queued"
                    && j.LastUpdated <= replayBefore
                    && ReplayableJobTypes.Contains(j.JobType))
                .OrderBy(j => j.CreatedAt)
                .Take(batchSize)
                .Select(j => new ReplayCandidate(j.Id, j.JobType, j.ReferenceId))
                .ToListAsync(stoppingToken);

            if (batch.Count == 0)
            {
                break;
            }

            totalScanned += batch.Count;

            var keys = batch
                .Select(b => $"{b.JobType}|{b.ReferenceId}")
                .Distinct()
                .ToHashSet(StringComparer.Ordinal);

            var recentCompletedKeys = await db.JobHistory
                .AsNoTracking()
                .Where(h => h.Status == "Completed"
                    && h.StartedAt >= completedSince
                    && h.JobType != null
                    && h.ReferenceId != null
                    && ReplayableJobTypes.Contains(h.JobType))
                .Select(h => h.JobType + "|" + h.ReferenceId)
                .ToListAsync(stoppingToken);

            var completedKeySet = recentCompletedKeys
                .Where(keys.Contains)
                .ToHashSet(StringComparer.Ordinal);

            var removeCompletedIds = batch
                .Where(b => completedKeySet.Contains($"{b.JobType}|{b.ReferenceId}"))
                .Select(b => b.Id)
                .ToList();

            if (removeCompletedIds.Count > 0)
            {
                await db.PendingJobs
                    .Where(j => removeCompletedIds.Contains(j.Id))
                    .ExecuteDeleteAsync(stoppingToken);
                totalRemovedCompleted += removeCompletedIds.Count;
            }

            var replayTargets = batch
                .Where(b => !completedKeySet.Contains($"{b.JobType}|{b.ReferenceId}"))
                .ToList();

            // Resolve manga file paths in one query for metadata/thumbnail jobs
            var mangaIds = replayTargets
                .Where(b => b.JobType is JobTypes.ProcessMangaThumbnail or JobTypes.ProcessMangaMetadata)
                .Select(b => int.TryParse(b.ReferenceId, out var id) ? id : 0)
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            var mangaPathById = mangaIds.Count == 0
                ? new Dictionary<int, string>()
                : await db.Mangas
                    .AsNoTracking()
                    .Where(m => mangaIds.Contains(m.MangaId))
                    .Select(m => new { m.MangaId, m.FilePath })
                    .ToDictionaryAsync(m => m.MangaId, m => m.FilePath, stoppingToken);

            var staleIds = new List<long>();
            var replayedIds = new List<long>();

            foreach (var job in replayTargets)
            {
                switch (job.JobType)
                {
                    case JobTypes.ProcessMangaFile:
                        await _bus.Publish<IProcessMangaFileJob>(new
                        {
                            FilePath = job.ReferenceId,
                            ForceUpdate = false,
                            ScanRootPath = string.Empty
                        }, stoppingToken);
                        replayedIds.Add(job.Id);
                        totalPublished++;
                        break;

                    case JobTypes.ProcessMangaThumbnail:
                        if (!TryResolveManga(job.ReferenceId, mangaPathById, out var thumbnailMangaId, out var thumbnailPath))
                        {
                            staleIds.Add(job.Id);
                            break;
                        }

                        await _bus.Publish<IProcessMangaThumbnailJob>(new
                        {
                            MangaId = thumbnailMangaId,
                            FilePath = thumbnailPath,
                            ForceUpdate = false
                        }, stoppingToken);
                        replayedIds.Add(job.Id);
                        totalPublished++;
                        break;

                    case JobTypes.ProcessMangaMetadata:
                        if (!TryResolveManga(job.ReferenceId, mangaPathById, out var metadataMangaId, out var metadataPath))
                        {
                            staleIds.Add(job.Id);
                            break;
                        }

                        await _bus.Publish<IProcessMangaMetadataJob>(new
                        {
                            MangaId = metadataMangaId,
                            FilePath = metadataPath,
                            MetadataPath = (string?)null,
                            ForceUpdate = false
                        }, stoppingToken);
                        replayedIds.Add(job.Id);
                        totalPublished++;
                        break;
                }
            }

            if (replayedIds.Count > 0)
            {
                var now = DateTimeOffset.UtcNow;
                await db.PendingJobs
                    .Where(j => replayedIds.Contains(j.Id))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(j => j.LastUpdated, now)
                        .SetProperty(j => j.RetryCount, j => j.RetryCount + 1), stoppingToken);
            }

            if (staleIds.Count > 0)
            {
                var now = DateTimeOffset.UtcNow;
                await db.PendingJobs
                    .Where(j => staleIds.Contains(j.Id))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(j => j.Status, "Stale")
                        .SetProperty(j => j.LastUpdated, now), stoppingToken);
                totalMarkedStale += staleIds.Count;
            }
        }

        _logger.LogInformation(
            "Pending job replay completed. Scanned={Scanned}, Published={Published}, RemovedCompleted={RemovedCompleted}, MarkedStale={MarkedStale}",
            totalScanned, totalPublished, totalRemovedCompleted, totalMarkedStale);
    }

    private static bool TryResolveManga(
        string referenceId,
        IReadOnlyDictionary<int, string> mangaPathById,
        out int mangaId,
        out string filePath)
    {
        mangaId = 0;
        filePath = string.Empty;

        if (!int.TryParse(referenceId, out mangaId))
        {
            return false;
        }

        if (!mangaPathById.TryGetValue(mangaId, out filePath) || string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        return true;
    }

    private sealed record ReplayCandidate(long Id, string JobType, string ReferenceId);
}
