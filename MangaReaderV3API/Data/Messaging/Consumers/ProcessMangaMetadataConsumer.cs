using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Monitoring;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Data;
using MassTransit;

namespace MangaReaderAPI.Data.Messaging.Consumers;

public class ProcessMangaMetadataConsumer(
    IMangaFileScanner mangaFileScanner,
    IPendingJobService pendingJobService,
    ILogger<ProcessMangaMetadataConsumer> logger) : IConsumer<IProcessMangaMetadataJob>
{
    private readonly IMangaFileScanner _mangaFileScanner = mangaFileScanner;
    private readonly IPendingJobService _pendingJobService = pendingJobService;
    private readonly ILogger<ProcessMangaMetadataConsumer> _logger = logger;

    public async Task Consume(ConsumeContext<IProcessMangaMetadataJob> context)
    {
        var message = context.Message;
        string referenceId = message.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        _logger.LogInformation("Processing metadata extraction for MangaID: {MangaId}, File: {FilePath}", message.MangaId, message.FilePath);

        try
        {
            // Mark job as Running
            await _pendingJobService.StartJobAsync(JobTypes.ProcessMangaMetadata, referenceId);

            await _mangaFileScanner.ExtractMetadataForMangaAsync(message.MangaId, message.MetadataPath);

            _logger.LogInformation("Metadata processing completed for MangaID: {MangaId}", message.MangaId);

            // Enrich job history with outcome
            if (context.TryGetPayload<JobHistoryObserver.JobHistoryPayload>(out var historyPayload))
            {
                historyPayload.Details = $"Extracted metadata from {System.IO.Path.GetFileName(message.MetadataPath ?? message.FilePath)} for MangaId: {message.MangaId}";
            }

            // Job completed successfully
            await _pendingJobService.RemovePendingJobAsync(JobTypes.ProcessMangaMetadata, referenceId);
        }
        catch (FileNotFoundException ex)
        {
            // Permanent failure - file doesn't exist
            _logger.LogWarning(ex, "Metadata file not found for MangaID: {MangaId}", message.MangaId);
            await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaMetadata, referenceId, $"File not found: {ex.Message}");
            JobHistoryObserver.SignalJobFailed(context, $"File not found: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            // Permanent failure - corrupt or invalid metadata
            _logger.LogWarning(ex, "Invalid metadata for MangaID: {MangaId}", message.MangaId);
            await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaMetadata, referenceId, $"Invalid data: {ex.Message}");
            JobHistoryObserver.SignalJobFailed(context, $"Invalid data: {ex.Message}");
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            // Transient failure - database issue, should retry
            _logger.LogWarning(ex, "Database error processing metadata for MangaID: {MangaId}. Will retry.", message.MangaId);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (TimeoutException ex)
        {
            // Transient failure - timeout, should retry
            _logger.LogWarning(ex, "Timeout processing metadata for MangaID: {MangaId}. Will retry.", message.MangaId);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (IOException ex)
        {
            // Could be transient (file locked) or permanent - let retry policy handle it
            _logger.LogWarning(ex, "IO error processing metadata for MangaID: {MangaId}. Will retry.", message.MangaId);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (Exception ex)
        {
            // Unknown exception - log and fail the job
            _logger.LogError(ex, "Unexpected error processing metadata for MangaID: {MangaId}", message.MangaId);
            await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaMetadata, referenceId, ex.Message);
            JobHistoryObserver.SignalJobFailed(context, ex.Message);
        }
    }
}
