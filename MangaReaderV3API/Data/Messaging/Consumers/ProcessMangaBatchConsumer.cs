using System.Diagnostics;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Monitoring;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Data.Messaging.Consumers
{
    public class ProcessMangaBatchConsumer : IConsumer<IProcessMangaBatchJob>
    {
        private readonly ILogger<ProcessMangaBatchConsumer> _logger;
        private readonly IMangaFileScanner _mangaFileScanner;
        private readonly IPendingJobService _pendingJobService;
        private readonly IPublishEndpoint _publishEndpoint;

        public ProcessMangaBatchConsumer(
            ILogger<ProcessMangaBatchConsumer> logger,
            IMangaFileScanner mangaFileScanner,
            IPendingJobService pendingJobService,
            IPublishEndpoint publishEndpoint)
        {
            _logger = logger;
            _mangaFileScanner = mangaFileScanner;
            _pendingJobService = pendingJobService;
            _publishEndpoint = publishEndpoint;
        }

        public async Task Consume(ConsumeContext<IProcessMangaBatchJob> context)
        {
            var batch = context.Message;
            if (batch.Items == null || batch.Items.Count == 0) return;

            string batchId = context.MessageId?.ToString() ?? Guid.NewGuid().ToString();
            _logger.LogInformation("Processing manga batch {BatchId} with {Count} items", batchId, batch.Items.Count);
            var sw = Stopwatch.StartNew();

            if (context.TryGetPayload<JobHistoryObserver.JobHistoryPayload>(out var historyPayload))
            {
                historyPayload.ReferenceName = $"Batch-{batchId}";
                historyPayload.Details = $"Processing batch of {batch.Items.Count} items";
            }

            // We track the batch as ONE job for UI purposes if needed,
            // but here we primarily care about the individual operations.

            // Mark batch job as running
            foreach (var item in batch.Items)
            {
                await _pendingJobService.StartJobAsync(JobTypes.ProcessMangaBatch, item.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            foreach (var item in batch.Items)
            {
                string referenceId = item.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                try
                {
                    // For each item in the batch, we perform the metadata extraction.
                    // This is synchronous within the consumer task but backgrounded overall.
                    // We don't publish individual jobs here to avoid the queue storm, 
                    // unless we explicitly want parallelization across workers.

                    // 1. Extract Metadata (Synchronous call to scanner logic)
                    await _mangaFileScanner.ExtractMetadataForMangaAsync(item.MangaId, item.FilePath, batch.ForceUpdate, null);

                    // 2. Add thumbnail job to pending list BEFORE publishing to prevent race conditions or missing jobs in UI
                    await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, referenceId);

                    // 3. Publish thumbnail job (we can still do this individually as it's the most intensive part)
                    // BUT we can also just do it here if we want to stay within the batch context.
                    // Let's publish individual thumbnail jobs so they can be distributed, 
                    // but since they are added AFTER the metadata extract, it spreads the load.

                    await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                    {
                        MangaId = item.MangaId,
                        FilePath = item.FilePath,
                        ForceUpdate = batch.ForceUpdate
                    });

                    // 4. Remove the batch job entry as this item is done
                    await _pendingJobService.RemovePendingJobAsync(JobTypes.ProcessMangaBatch, referenceId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing item {MangaId} in batch {BatchId}", item.MangaId, batchId);
                    await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaBatch, referenceId, ex.Message);
                }
            }

            sw.Stop();
            _logger.LogInformation("Completed manga batch {BatchId} in {ElapsedMs}ms", batchId, sw.ElapsedMilliseconds);
        }
    }
}
