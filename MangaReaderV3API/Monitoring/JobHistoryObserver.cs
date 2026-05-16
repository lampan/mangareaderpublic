using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using MassTransit;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Data.Messaging.Contracts;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Monitoring
{
    /// <summary>
    /// MassTransit observer for tracking queue history in the database.
    /// Tracks high-level message processing.
    /// </summary>
    public class JobHistoryObserver : IConsumeObserver
    {
        private readonly IJobHistoryService _historyService;
        private readonly ILogger<JobHistoryObserver> _logger;
        // Map MessageId -> (Database HistoryId, StartedAt timestamp)
        private readonly ConcurrentDictionary<Guid, (long HistoryId, DateTime StartedAt)> _activeJobs = new();
        private int _consumeCount;

        public JobHistoryObserver(IJobHistoryService historyService, ILogger<JobHistoryObserver> logger)
        {
            _historyService = historyService;
            _logger = logger;
        }

        public async Task PreConsume<T>(ConsumeContext<T> context) where T : class
        {
            if (context.MessageId.HasValue)
            {
                try
                {
                    var jobName = typeof(T).Name;
                    string? jobType = null;
                    string? referenceId = null;
                    string? referenceName = null;
                    string? details = null;

                    // Extract context from known message types (use stable key constants)
                    if (context.Message is IProcessMangaFileJob processJob)
                    {
                        jobType = Data.JobTypes.ProcessMangaFile;
                        referenceId = processJob.FilePath;
                        details = $"Processing file: {System.IO.Path.GetFileName(processJob.FilePath)}";
                    }
                    else if (context.Message is IProcessMangaThumbnailJob thumbnailJob)
                    {
                        jobType = Data.JobTypes.ProcessMangaThumbnail;
                        referenceId = thumbnailJob.MangaId.ToString();
                        details = $"Generating thumbnail for MangaId: {thumbnailJob.MangaId}, File: {System.IO.Path.GetFileName(thumbnailJob.FilePath)}";
                    }
                    else if (context.Message is IProcessMangaMetadataJob processMetaJob)
                    {
                        jobType = Data.JobTypes.ProcessMangaMetadata;
                        referenceId = processMetaJob.MangaId.ToString();
                        details = $"Extracting metadata for MangaId: {processMetaJob.MangaId}, File: {System.IO.Path.GetFileName(processMetaJob.FilePath)}";
                    }
                    else if (context.Message is IMangaProcessedEvent processedEvent)
                    {
                        jobType = Data.JobTypes.MangaProcessed;
                        referenceId = processedEvent.MangaId.ToString();
                        referenceName = processedEvent.Title;
                        details = $"Completed processing: {processedEvent.Title}";
                    }
                    else if (context.Message is IProcessMangaBatchJob)
                    {
                        jobType = Data.JobTypes.ProcessMangaBatch;
                        details = "Batch processing manga files";
                    }
                    else if (context.Message is IScanDirectoryJob
                        or IProcessFileDeletedJob
                        or IRunHealthCheckJob
                        or ICleanOrphanedMangaJob
                        or IRepairCategoriesJob
                        or IBulkDeleteMangaJob
                        or IBulkDeleteCategoriesJob
                        or ICreateBackupJob
                        or IRestoreBackupJob
                        or IImportOldBackupJob)
                    {
                        // These consumers manage their own job history (StartJobAsync/CompleteJobAsync/FailJobAsync)
                        // with richer progress details. Skip observer tracking to avoid duplicate rows.
                        return;
                    }

                    var id = await _historyService.StartJobAsync(jobName, context.MessageId.Value.ToString(), jobType, referenceId, referenceName, details);
                    _activeJobs[context.MessageId.Value] = (id, DateTime.UtcNow);

                    // Periodically clean up stale entries (every 100 calls)
                    if (Interlocked.Increment(ref _consumeCount) % 100 == 0)
                    {
                        CleanupStaleEntries();
                    }

                    // Make historyId available to the consumer via payload
                    context.GetOrAddPayload(() => new JobHistoryPayload(id));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to start job history for {JobName}", typeof(T).Name);
                }
            }
        }

        /// <summary>
        /// Payload that provides the job history ID to consumers.
        /// Consumers can set ReferenceName and Details to enrich the history entry
        /// with outcome information (e.g., manga title, result summary).
        /// </summary>
        public class JobHistoryPayload
        {
            public long JobHistoryId { get; }

            /// <summary>Manga title or other reference name discovered during processing.</summary>
            public string? ReferenceName { get; set; }

            /// <summary>Outcome details to record when the job completes or fails.</summary>
            public string? Details { get; set; }

            public JobHistoryPayload(long id) => JobHistoryId = id;
        }

        /// <summary>
        /// Payload that consumers set when they handle a permanent failure without rethrowing.
        /// PostConsume checks for this to correctly mark the job as failed in history.
        /// </summary>
        public class JobFailedPayload
        {
            public string ErrorMessage { get; }
            public JobFailedPayload(string errorMessage) => ErrorMessage = errorMessage;
        }

        /// <summary>
        /// Helper for consumers to signal a handled failure to the observer.
        /// Call this before returning from a catch block that doesn't rethrow.
        /// </summary>
        public static void SignalJobFailed<T>(ConsumeContext<T> context, string errorMessage) where T : class
        {
            context.GetOrAddPayload(() => new JobFailedPayload(errorMessage));
        }

        public async Task PostConsume<T>(ConsumeContext<T> context) where T : class
        {
            if (context.MessageId.HasValue && _activeJobs.TryRemove(context.MessageId.Value, out var entry))
            {
                try
                {
                    // Get enriched details from payload if consumer set them
                    string? details = null;
                    string? referenceName = null;
                    if (context.TryGetPayload<JobHistoryPayload>(out var payload))
                    {
                        details = payload.Details;
                        referenceName = payload.ReferenceName;
                    }

                    // Check if the consumer signaled a handled failure
                    if (context.TryGetPayload<JobFailedPayload>(out var failedPayload))
                    {
                        await _historyService.FailJobAsync(entry.HistoryId, failedPayload.ErrorMessage, details, referenceName);
                    }
                    else
                    {
                        await _historyService.CompleteJobAsync(entry.HistoryId, details, referenceName);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to update job history for {JobName}", typeof(T).Name);
                }
            }
        }

        public async Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception) where T : class
        {
            if (context.MessageId.HasValue && _activeJobs.TryRemove(context.MessageId.Value, out var entry))
            {
                try
                {
                    // Get enriched details from payload if consumer set them
                    string? details = null;
                    string? referenceName = null;
                    if (context.TryGetPayload<JobHistoryPayload>(out var payload))
                    {
                        details = payload.Details;
                        referenceName = payload.ReferenceName;
                    }

                    await _historyService.FailJobAsync(entry.HistoryId, exception.Message, details, referenceName);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to fail job history for {JobName}", typeof(T).Name);
                }
            }
        }
        private void CleanupStaleEntries()
        {
            var cutoff = DateTime.UtcNow.AddHours(-1);
            var staleKeys = _activeJobs
                .Where(kvp => kvp.Value.StartedAt < cutoff)
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in staleKeys)
            {
                if (_activeJobs.TryRemove(key, out var staleEntry))
                {
                    _logger.LogWarning(
                        "Removed stale job tracking entry: MessageId={MessageId}, HistoryId={HistoryId}, StartedAt={StartedAt}",
                        key, staleEntry.HistoryId, staleEntry.StartedAt);
                }
            }

            if (staleKeys.Count > 0)
            {
                _logger.LogInformation("Cleaned up {Count} stale job tracking entries", staleKeys.Count);
            }
        }
    }
}
