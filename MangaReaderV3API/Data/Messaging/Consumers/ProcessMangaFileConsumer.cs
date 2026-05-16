using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Monitoring;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;

namespace MangaReaderAPI.Data.Messaging.Consumers;

public class ProcessMangaFileConsumer(
    IMangaFileScanner mangaFileScanner,
    IPendingJobService pendingJobService,
    ILogger<ProcessMangaFileConsumer> logger) : IConsumer<IProcessMangaFileJob>
{
    private readonly IMangaFileScanner _mangaFileScanner = mangaFileScanner;
    private readonly IPendingJobService _pendingJobService = pendingJobService;
    private readonly ILogger<ProcessMangaFileConsumer> _logger = logger;

    private const string JobType = "ProcessMangaFile";

    public async Task Consume(ConsumeContext<IProcessMangaFileJob> context)
    {
        var message = context.Message;

        // Check availability and lock the job
        if (!await _pendingJobService.StartJobAsync(JobType, message.FilePath))
        {
            _logger.LogInformation("Job for {FilePath} is no longer pending or was cancelled. Skipping.", message.FilePath);
            return;
        }

        _logger.LogInformation("Processing manga file via queue: {FilePath}", message.FilePath);

        try
        {
            var result = await _mangaFileScanner.ProcessMangaFileAsync(
                message.FilePath,
                message.ForceUpdate,
                deferSave: false,
                scanRootPath: message.ScanRootPath,
                cancellationToken: context.CancellationToken);

            if (result != null)
            {
                // Enrich job history with manga details
                if (context.TryGetPayload<JobHistoryObserver.JobHistoryPayload>(out var historyPayload))
                {
                    historyPayload.ReferenceName = result.Title;
                    historyPayload.Details = $"Processed '{result.Title}' ({System.IO.Path.GetFileName(result.FilePath)})";
                }

                await context.Publish<IMangaProcessedEvent>(new
                {
                    MangaId = result.MangaId,
                    Title = result.Title,
                    FilePath = result.FilePath,
                    IsNew = true // Simplification for now
                });
            }

            // Remove on success
            await _pendingJobService.RemovePendingJobAsync(JobType, message.FilePath);
        }
        catch (FileNotFoundException ex)
        {
            // Permanent failure - file doesn't exist, no point retrying
            _logger.LogWarning(ex, "File not found: {FilePath}", message.FilePath);
            await _pendingJobService.FailJobAsync(JobType, message.FilePath, $"File not found: {ex.Message}");
            JobHistoryObserver.SignalJobFailed(context, $"File not found: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            // Permanent failure - corrupt archive or invalid data
            _logger.LogWarning(ex, "Invalid data in file: {FilePath}", message.FilePath);
            await _pendingJobService.FailJobAsync(JobType, message.FilePath, $"Invalid data: {ex.Message}");
            JobHistoryObserver.SignalJobFailed(context, $"Invalid data: {ex.Message}");
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            // Transient failure - database issue, should retry
            _logger.LogWarning(ex, "Database error processing {FilePath}. Will retry.", message.FilePath);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (TimeoutException ex)
        {
            // Transient failure - timeout, should retry
            _logger.LogWarning(ex, "Timeout processing {FilePath}. Will retry.", message.FilePath);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (IOException ex)
        {
            // Could be transient (file locked) or permanent - let retry policy handle it
            _logger.LogWarning(ex, "IO error processing {FilePath}. Will retry.", message.FilePath);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (Exception ex)
        {
            // Unknown exception - log and fail the job
            _logger.LogError(ex, "Unexpected error processing manga file {FilePath}", message.FilePath);
            await _pendingJobService.FailJobAsync(JobType, message.FilePath, ex.Message);
            JobHistoryObserver.SignalJobFailed(context, ex.Message);
        }
    }
}
