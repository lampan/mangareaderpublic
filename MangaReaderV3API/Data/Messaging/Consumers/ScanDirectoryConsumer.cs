using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Utils;
using MassTransit;
using Microsoft.Extensions.Options;

using MangaReaderAPI.Data.Interfaces;

namespace MangaReaderAPI.Data.Messaging.Consumers;

public class ScanDirectoryConsumer(
    IPublishEndpoint publishEndpoint,
    IOptions<MangaDirectoryWatcherOptions> options,
    IFileProcessingHelper fileProcessingHelper,
    ILogger<ScanDirectoryConsumer> logger,
    IScanStateService scanStateService,
    IMangaRepository mangaRepository,
    IPendingJobService pendingJobService,
    IJobHistoryService jobHistoryService,
    ISystemConfigService configService) : IConsumer<IScanDirectoryJob>
{
    private readonly IPublishEndpoint _publishEndpoint = publishEndpoint;
    private readonly MangaDirectoryWatcherOptions _options = options.Value;
    private readonly IFileProcessingHelper _fileProcessingHelper = fileProcessingHelper;
    private readonly ILogger<ScanDirectoryConsumer> _logger = logger;
    private readonly IScanStateService _scanStateService = scanStateService;
    private readonly IMangaRepository _mangaRepository = mangaRepository;
    private readonly IPendingJobService _pendingJobService = pendingJobService;
    private readonly IJobHistoryService _jobHistoryService = jobHistoryService;
    private readonly ISystemConfigService _configService = configService;

    private const string JobType = "ProcessMangaFile";
    private int BatchSize => _configService.GetValue("FileProcessing.ScanBatchSize", 100);
    private int BatchDelayMs => _configService.GetValue("FileProcessing.ScanBatchDelayMs", 200);

    public async Task Consume(ConsumeContext<IScanDirectoryJob> context)
    {
        var message = context.Message;
        var directoryPath = _fileProcessingHelper.NormalizePath(message.DirectoryPath);
        long historyId = 0;

        try
        {
            // Start job history tracking
            historyId = await _jobHistoryService.StartJobAsync(
                "ScanDirectory",
                jobId: context.MessageId?.ToString(),
                jobType: "DirectoryScan",
                referenceId: directoryPath,
                referenceName: Path.GetFileName(directoryPath.TrimEnd(Path.DirectorySeparatorChar)),
                details: $"Scanning: {directoryPath}");

            if (!Directory.Exists(directoryPath))
            {
                _logger.LogWarning("Directory does not exist: {DirectoryPath}", directoryPath);
                await _jobHistoryService.FailJobAsync(historyId, $"Directory does not exist: {directoryPath}");
                return;
            }

            _logger.LogInformation("Scanning directory to enqueue files: {DirectoryPath}", directoryPath);

            var supportedExtensionTypes = FileExtensionHelper.GetFileExtensionTypes(_options.SupportedExtensions);

            // Get metadata map to check for existing files
            var metadataMap = await _mangaRepository.GetMangaMetadataMapAsync(directoryPath);
            _logger.LogInformation("Retrieved metadata for {Count} existing manga in this directory tree.", metadataMap.Count);

            // First pass: collect all files that need processing (don't publish yet)
            var filesToProcess = new List<string>();
            int skippedCount = 0;
            int errorCount = 0;

            // Use EnumerationOptions to handle long paths and skip inaccessible files
            var enumOptions = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true, // Skip files/folders we can't access
                AttributesToSkip = FileAttributes.System // Skip system files
            };

            foreach (var file in Directory.EnumerateFiles(directoryPath, "*.*", enumOptions))
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if ((FileExtensionHelper.GetFileExtensionType(file) & supportedExtensionTypes) == 0)
                        continue;

                    var normalizedPath = _fileProcessingHelper.NormalizePath(file);

                    if (!message.ForceUpdate && metadataMap.TryGetValue(normalizedPath, out var meta))
                    {
                        var fileInfo = new FileInfo(normalizedPath);
                        if (fileInfo.Exists && fileInfo.Length == meta.Size &&
                            meta.LastModified.HasValue &&
                            Math.Abs((fileInfo.LastWriteTimeUtc - meta.LastModified.Value.UtcDateTime).TotalSeconds) < 1.0 &&
                            meta.ThumbnailPath != null)
                        {
                            // File matches DB exactly AND has a thumbnail, skip it
                            skippedCount++;
                            continue;
                        }
                    }

                    filesToProcess.Add(normalizedPath);
                }
                catch (PathTooLongException)
                {
                    _logger.LogWarning("Path too long, skipping: {FilePath}", file.Length > 200 ? file[..200] + "..." : file);
                    errorCount++;
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    _logger.LogWarning("Cannot access file, skipping: {FilePath} - {Error}", file, ex.Message);
                    errorCount++;
                }
            }

            if (errorCount > 0)
            {
                _logger.LogWarning("Skipped {ErrorCount} files due to access errors in {DirectoryPath}", errorCount, directoryPath);
            }

            _logger.LogInformation(
                "Found {ToProcess} files to process, {Skipped} unchanged files skipped in {DirectoryPath}",
                filesToProcess.Count, skippedCount, directoryPath);

            if (filesToProcess.Count == 0)
            {
                _logger.LogInformation("No files to process in {DirectoryPath}", directoryPath);
                return;
            }

            // Second pass: publish in batches with rate limiting
            int enqueuedCount = 0;
            int alreadyPendingCount = 0;
            int batchNumber = 0;
            int totalBatches = (int)Math.Ceiling(filesToProcess.Count / (double)BatchSize);

            foreach (var batch in filesToProcess.Chunk(BatchSize))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                batchNumber++;

                foreach (var normalizedPath in batch)
                {
                    // If forcing update, remove any existing pending job so we can re-queue it
                    if (message.ForceUpdate)
                    {
                        await _pendingJobService.RemovePendingJobAsync(JobType, normalizedPath);
                    }

                    // Check if already pending in queue (prevents duplicate queuing)
                    if (await _pendingJobService.TryAddPendingJobAsync(JobType, normalizedPath))
                    {
                        await _publishEndpoint.Publish<IProcessMangaFileJob>(new
                        {
                            FilePath = normalizedPath,
                            ForceUpdate = message.ForceUpdate,
                            ScanRootPath = directoryPath
                        }, context.CancellationToken);

                        enqueuedCount++;
                    }
                    else
                    {
                        alreadyPendingCount++;
                    }
                }

                // Log progress every 10 batches or at the end
                if (batchNumber % 10 == 0 || batchNumber == totalBatches)
                {
                    _logger.LogInformation(
                        "Progress: Batch {Current}/{Total} - Enqueued {Enqueued} files so far",
                        batchNumber, totalBatches, enqueuedCount);
                }

                // Rate limit: delay between batches to avoid overwhelming the queue
                if (batchNumber < totalBatches)
                {
                    await Task.Delay(BatchDelayMs, context.CancellationToken);
                }
            }

            _logger.LogInformation(
                "Completed: Enqueued {Enqueued} manga files ({Pending} already pending, {Skipped} unchanged) from {DirectoryPath}",
                enqueuedCount, alreadyPendingCount, skippedCount, directoryPath);

            // Complete job with summary
            var summary = $"Enqueued: {enqueuedCount}, Skipped: {skippedCount}, Already Pending: {alreadyPendingCount}";
            if (errorCount > 0)
            {
                summary += $", Errors: {errorCount} (files skipped due to access issues)";
            }
            await _jobHistoryService.UpdateJobDetailsAsync(historyId, details: summary);
            await _jobHistoryService.CompleteJobAsync(historyId);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Directory scan was cancelled for {DirectoryPath}", directoryPath);
            if (historyId > 0)
            {
                await _jobHistoryService.FailJobAsync(historyId, "Scan was cancelled");
            }
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while scanning directory {DirectoryPath} for enqueuing", directoryPath);
            if (historyId > 0)
            {
                await _jobHistoryService.FailJobAsync(historyId, ex.Message);
            }
            throw;
        }
        finally
        {
            _scanStateService.FinishScan(directoryPath);
        }
    }
}
