using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data;
using MangaReaderAPI.Monitoring;

namespace MangaReaderAPI.Data.Messaging.Consumers;

public class ProcessMangaThumbnailConsumer(
    IMangaRepository mangaRepository,
    IFileProcessingService fileProcessingService,
    IPendingJobService pendingJobService,
    ILogger<ProcessMangaThumbnailConsumer> logger) : IConsumer<IProcessMangaThumbnailJob>
{
    private readonly IMangaRepository _mangaRepository = mangaRepository;
    private readonly IFileProcessingService _fileProcessingService = fileProcessingService;
    private readonly IPendingJobService _pendingJobService = pendingJobService;
    private readonly ILogger<ProcessMangaThumbnailConsumer> _logger = logger;

    public async Task Consume(ConsumeContext<IProcessMangaThumbnailJob> context)
    {
        var message = context.Message;
        string referenceId = message.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        _logger.LogInformation("Processing thumbnail for MangaID: {MangaId}, File: {FilePath}", message.MangaId, message.FilePath);

        try
        {
            // Mark job as Running
            await _pendingJobService.StartJobAsync(JobTypes.ProcessMangaThumbnail, referenceId);
            var mangaDto = await _mangaRepository.GetByIdAsync(message.MangaId);
            if (mangaDto == null)
            {
                _logger.LogWarning("Manga not found for thumbnail generation. ID: {MangaId}", message.MangaId);
                await _pendingJobService.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, referenceId);
                return;
            }

            // Enrich job history with manga title
            if (context.TryGetPayload<JobHistoryObserver.JobHistoryPayload>(out var historyPayload))
            {
                historyPayload.ReferenceName = mangaDto.Title;
            }

            // DTO -> Entity (Simplified map solely for passing to service)
            var mangaEntity = new Manga
            {
                MangaId = mangaDto.MangaId,
                FilePath = mangaDto.FilePath,
                FileHash = mangaDto.FileHash, // Include for content-based thumbnail paths
                ThumbnailPath = mangaDto.ThumbnailPath,
                ThumbnailLastModified = mangaDto.ThumbnailLastModified
            };

            // Ensure FileHash is present for correct thumbnail path generation
            if (string.IsNullOrEmpty(mangaEntity.FileHash) && !string.IsNullOrEmpty(mangaEntity.FilePath) && File.Exists(mangaEntity.FilePath))
            {
                _logger.LogWarning("FileHash missing for MangaID: {MangaId}. Calculating it now to ensure correct thumbnail path.", message.MangaId);
                try
                {
                    mangaEntity.FileHash = await _fileProcessingService.CalculateFileHashAsync(mangaEntity.FilePath);
                    _logger.LogDebug("Calculated FileHash for MangaID: {MangaId}: {FileHash}", message.MangaId, mangaEntity.FileHash);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to calculate FileHash for MangaID: {MangaId}", message.MangaId);
                }
            }

            // Check if generation is needed
            if (!message.ForceUpdate &&
                !string.IsNullOrEmpty(mangaEntity.ThumbnailPath) &&
                File.Exists(mangaEntity.ThumbnailPath) &&
                mangaEntity.ThumbnailLastModified.HasValue &&
                (DateTime.UtcNow - mangaEntity.ThumbnailLastModified.Value).TotalDays < 30)
            {
                _logger.LogDebug("Thumbnail is up to date, skipping generation for ID: {MangaId}", message.MangaId);
                await _pendingJobService.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, referenceId);
                return;
            }

            var thumbnailPage = await _fileProcessingService.CreateMangaThumbnailAsync(mangaEntity);

            if (thumbnailPage != null && !string.IsNullOrEmpty(thumbnailPage.ThumbnailImagePath))
            {
                // Use dedicated UpdateThumbnailAsync which uses raw SQL to avoid race conditions
                // where other parallel updates (like metadata or scanner) might overwrite our changes
                var success = await _mangaRepository.UpdateThumbnailAsync(
                    message.MangaId,
                    thumbnailPage.ThumbnailImagePath,
                    DateTimeOffset.UtcNow);

                if (success)
                {
                    _logger.LogInformation("Updated thumbnail for MangaID: {MangaId}, saved path: '{SavedPath}'",
                        message.MangaId, thumbnailPage.ThumbnailImagePath);

                    // Job completed successfully - enrich history with outcome
                    if (context.TryGetPayload<JobHistoryObserver.JobHistoryPayload>(out var successPayload))
                    {
                        successPayload.Details = $"Thumbnail generated: {thumbnailPage.ThumbnailImagePath} for '{mangaDto.Title}'";
                    }
                    _logger.LogInformation("Removing pending job for MangaID: {MangaId}", message.MangaId);
                    await _pendingJobService.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, referenceId);
                }
                else
                {
                    _logger.LogWarning("Failed to update thumbnail in DB for MangaID: {MangaId} (0 rows affected)", message.MangaId);
                    await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaThumbnail, referenceId, "Failed to update thumbnail in database");
                    JobHistoryObserver.SignalJobFailed(context, "Failed to update thumbnail in database");
                }
            }
            else
            {
                // Thumbnail generation returned null — the archive contains no decodable images
                // (e.g. video-only archive). Write an empty-string sentinel so the directory
                // scanner knows this was already attempted and won't re-queue on every restart.
                // (null = never tried; "" = tried, permanently unavailable)
                _logger.LogWarning(
                    "Failed to create thumbnail for MangaID: {MangaId} — archive may contain only unsupported formats (video, etc.). Marking as thumbnail-unavailable.",
                    message.MangaId);
                await _mangaRepository.UpdateThumbnailAsync(message.MangaId, string.Empty, null);
                await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaThumbnail, referenceId, "No decodable image found in archive");
                JobHistoryObserver.SignalJobFailed(context, "No decodable image found in archive");
            }
        }
        catch (FileNotFoundException ex)
        {
            // Permanent failure - file doesn't exist, no point retrying
            _logger.LogWarning(ex, "File not found for thumbnail generation. MangaID: {MangaId}, File: {FilePath}",
                message.MangaId, message.FilePath);
            await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaThumbnail, referenceId, $"File not found: {ex.Message}");
            JobHistoryObserver.SignalJobFailed(context, $"File not found: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            // Permanent failure - corrupt archive or invalid data
            _logger.LogWarning(ex, "Invalid data in archive for MangaID: {MangaId}", message.MangaId);
            await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaThumbnail, referenceId, $"Invalid data: {ex.Message}");
            JobHistoryObserver.SignalJobFailed(context, $"Invalid data: {ex.Message}");
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            // Transient failure - database issue, should retry
            _logger.LogWarning(ex, "Database error during thumbnail processing for MangaID: {MangaId}. Will retry.", message.MangaId);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (TimeoutException ex)
        {
            // Transient failure - timeout, should retry
            _logger.LogWarning(ex, "Timeout during thumbnail processing for MangaID: {MangaId}. Will retry.", message.MangaId);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (IOException ex)
        {
            // Could be transient (file locked) or permanent - let retry policy handle it
            _logger.LogWarning(ex, "IO error during thumbnail processing for MangaID: {MangaId}. Will retry.", message.MangaId);
            throw; // Rethrow to trigger MassTransit retry
        }
        catch (Exception ex)
        {
            // Unknown exception - log and fail the job
            _logger.LogError(ex, "Unexpected error creating thumbnail for MangaID: {MangaId}", message.MangaId);
            await _pendingJobService.FailJobAsync(JobTypes.ProcessMangaThumbnail, referenceId, ex.Message);
            JobHistoryObserver.SignalJobFailed(context, ex.Message);
        }
    }
}
