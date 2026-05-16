using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Enums;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Utils;
using Microsoft.Extensions.Options;
using SharpCompress.Archives;
using MassTransit;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data;

namespace MangaReaderAPI.Services
{
    public class MangaFileScanner(
        IMangaRepository mangaRepository,
        ILogger<MangaFileScanner> logger,
        IOptions<MangaDirectoryWatcherOptions> options,
        IFileProcessingService fileProcessingService,
        IFileProcessingHelper fileProcessingHelper,
        IMangaMetadataReader mangaMetadataReader,
        IArchiveService archiveService,
        IPublishEndpoint publishEndpoint,
        IPendingJobService pendingJobService,
        ISystemConfigService configService) : IMangaFileScanner
    {
        private readonly IMangaRepository _mangaRepository = mangaRepository;
        private readonly ILogger<MangaFileScanner> _logger = logger;
        private readonly MangaDirectoryWatcherOptions _options = options.Value;
        private readonly IFileProcessingService _fileProcessingService = fileProcessingService;
        private readonly IFileProcessingHelper _fileProcessingHelper = fileProcessingHelper;
        private readonly IMangaMetadataReader _mangaMetadataReader = mangaMetadataReader;
        private readonly IArchiveService _archiveService = archiveService;
        private readonly IPublishEndpoint _publishEndpoint = publishEndpoint;
        private readonly IPendingJobService _pendingJobService = pendingJobService;
        private readonly ISystemConfigService _configService = configService;

        /// <summary>
        /// Scans a directory and all its subdirectories for manga files and adds them to the database
        /// </summary>
        /// <param name="directoryPath">The root directory to scan</param>
        /// <param name="cancellationToken">Optional cancellation token to cancel the operation</param>
        /// <returns>A tuple containing the number of files processed and the number of files added</returns>
        public async Task<(int processed, int added)> ScanDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(directoryPath))
            {
                _logger.LogWarning("Directory does not exist: {DirectoryPath}", directoryPath);
                return (0, 0);
            }

            _logger.LogInformation("Starting scan of directory: {DirectoryPath}", directoryPath);

            // Get all files with supported extensions
            var filesSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                cancellationToken.ThrowIfCancellationRequested(); // Check cancellation at the start

                // Use EnumerateFiles instead of GetFiles for better memory efficiency
                // and process files as they're found rather than waiting for all files
                var supportedExtensionTypes = FileExtensionHelper.GetFileExtensionTypes(_options.SupportedExtensions);
                List<string> foundFiles = [.. Directory.EnumerateFiles(directoryPath, "*.*", SearchOption.AllDirectories)
                    .Where(file => (FileExtensionHelper.GetFileExtensionType(file) & supportedExtensionTypes) != 0)
                    .Select(file => _fileProcessingHelper.NormalizePath(file))];

                cancellationToken.ThrowIfCancellationRequested(); // Check cancellation after file enumeration

                _logger.LogInformation("Found {Count} manga files in {DirectoryPath}",
                    foundFiles.Count, directoryPath);

                // Add unique files to the set
                foreach (var file in foundFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (filesSet.Add(file))
                    {
                        _logger.LogDebug("Added unique file: {FilePath}", file);
                    }
                }

                List<string> uniqueFiles = [.. filesSet];
                _logger.LogInformation("Found {UniqueCount} unique manga files in {DirectoryPath}",
                    uniqueFiles.Count, directoryPath);

                // Fetch metadata map for fast-scan heuristic
                var metadataMap = await _mangaRepository.GetMangaMetadataMapAsync(directoryPath);
                _logger.LogInformation("Retrieved metadata for {Count} existing manga in this directory tree.", metadataMap.Count);

                // Process files in parallel with controlled concurrency
                int processedCount = 0;
                int addedCount = 0;
                int skippedCount = 0;

                // Determine optimal batch size and parallelism based on system resources
                int maxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount);
                using var semaphore = new SemaphoreSlim(maxDegreeOfParallelism, maxDegreeOfParallelism);

                // Buffer for bulk creation
                var importBuffer = new List<(Manga Manga, MangaRelations Relations)>();
                object bufferLock = new object();
                int BULK_THRESHOLD = _configService.GetValue("FileProcessing.BulkThreshold", 50);

                var tasks = uniqueFiles.Select(async file =>
                {
                    // Fast-scan heuristic: check if file is unchanged based on metadata
                    var normalizedFile = _fileProcessingHelper.NormalizePath(file);
                    if (metadataMap.TryGetValue(normalizedFile, out var meta))
                    {
                        try
                        {
                            var fileInfo = new FileInfo(normalizedFile);
                            if (fileInfo.Exists && fileInfo.Length == meta.Size &&
                                Math.Abs((fileInfo.LastWriteTimeUtc - meta.LastModified.GetValueOrDefault().UtcDateTime).TotalSeconds) < 1.0 &&
                                meta.ThumbnailPath != null)
                            {
                                // File is unchanged and has thumbnail, skip it
                                Interlocked.Increment(ref skippedCount);
                                Interlocked.Increment(ref processedCount);
                                return;
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Error checking metadata for file: {FilePath}. Falling back to full scan.", normalizedFile);
                        }
                    }

                    await semaphore.WaitAsync(cancellationToken);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        // Process the file but defer saving to DB for new entries
                        var result = await ProcessMangaFileAsync(file, false, true, directoryPath, cancellationToken);

                        if (result != null)
                        {
                            // If ID is 0, it means it was deferred and needs bulk creation
                            if (result.MangaId == 0)
                            {
                                var relations = new MangaRelations
                                {
                                    MangaTags = result.MangaTags != null ? [.. result.MangaTags] : null,
                                    MangaAuthors = result.MangaAuthors != null ? [.. result.MangaAuthors] : null,
                                    MangaArtists = result.MangaArtists != null ? [.. result.MangaArtists] : null,
                                    MangaEvents = result.MangaEvents != null ? [.. result.MangaEvents] : null,
                                    MangaGroups = result.MangaGroups != null ? [.. result.MangaGroups] : null,
                                    MangaSeries = result.MangaSeries != null ? [.. result.MangaSeries] : null,
                                    MangaMagazines = result.MangaMagazines != null ? [.. result.MangaMagazines] : null
                                };

                                List<(Manga Manga, MangaRelations Relations)>? batchToProcess = null;

                                lock (bufferLock)
                                {
                                    importBuffer.Add((result, relations));
                                    if (importBuffer.Count >= BULK_THRESHOLD)
                                    {
                                        batchToProcess = [.. importBuffer];
                                        importBuffer.Clear();
                                    }
                                }

                                if (batchToProcess != null)
                                {
                                    _logger.LogInformation("Importing batch of {Count} new manga entries...", batchToProcess.Count);
                                    await _mangaRepository.BulkCreateAsync(batchToProcess);

                                    // Update category LastModified for all categories in this batch
                                    var categoryIds = batchToProcess
                                        .Where(item => item.Manga.CategoryId.HasValue)
                                        .Select(item => item.Manga.CategoryId!.Value)
                                        .Distinct();
                                    foreach (var categoryId in categoryIds)
                                    {
                                        await _mangaRepository.UpdateCategoryLastModifiedAsync(categoryId);
                                    }

                                    // Publish batch job for thumbnail and metadata generation
                                    try
                                    {
                                        var identifiers = batchToProcess.Select(item =>
                                            item.Manga.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                        ).ToList();

                                        await _pendingJobService.BulkAddPendingJobsAsync(JobTypes.ProcessMangaBatch, identifiers);

                                        await _publishEndpoint.Publish<IProcessMangaBatchJob>(new
                                        {
                                            Items = batchToProcess.Select(item => new MangaBatchItem
                                            {
                                                MangaId = item.Manga.MangaId,
                                                FilePath = item.Manga.FilePath ?? string.Empty
                                            }).ToList(),
                                            ForceUpdate = false
                                        }, cancellationToken);
                                    }
                                    catch (Exception ex)
                                    {
                                        _logger.LogError(ex, "Failed to publish batch job");
                                    }

                                    Interlocked.Add(ref addedCount, batchToProcess.Count);

                                    // Aggressive GC after a bulk import
                                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                                }
                            }
                            else
                            {
                                // It was an update or already saved
                                Interlocked.Increment(ref addedCount);
                            }
                        }

                        Interlocked.Increment(ref processedCount);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing file: {FilePath}", file);
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                })
                .ToList();

                try
                {
                    await Task.WhenAll(tasks);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogInformation("Scan operation was cancelled.");
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected error during parallel scan processing.");
                }

                // Final flush of remaining items in importBuffer
                if (importBuffer.Count > 0)
                {
                    _logger.LogInformation("Flushing final batch of {Count} new manga entries...", importBuffer.Count);
                    var finalImportBatch = importBuffer.ToList();
                    await _mangaRepository.BulkCreateAsync(finalImportBatch);

                    // Update category LastModified for all categories in this batch
                    var finalCategoryIds = finalImportBatch
                        .Where(item => item.Manga.CategoryId.HasValue)
                        .Select(item => item.Manga.CategoryId!.Value)
                        .Distinct();
                    foreach (var categoryId in finalCategoryIds)
                    {
                        await _mangaRepository.UpdateCategoryLastModifiedAsync(categoryId);
                    }

                    // Publish batch job for thumbnail and metadata generation
                    try
                    {
                        var identifiers = finalImportBatch.Select(item =>
                            item.Manga.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        ).ToList();

                        await _pendingJobService.BulkAddPendingJobsAsync(JobTypes.ProcessMangaBatch, identifiers);

                        await _publishEndpoint.Publish<IProcessMangaBatchJob>(new
                        {
                            Items = finalImportBatch.Select(item => new MangaBatchItem
                            {
                                MangaId = item.Manga.MangaId,
                                FilePath = item.Manga.FilePath ?? string.Empty
                            }).ToList(),
                            ForceUpdate = false
                        }, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to publish batch job for final batch");
                    }

                    addedCount += finalImportBatch.Count;
                    importBuffer.Clear();
                }

                _logger.LogInformation("Scan complete. Processed {ProcessedCount} unique files, skipped {SkippedCount} unchanged, added/updated {AddedCount} manga",
                    processedCount, skippedCount, addedCount);

                return (processedCount, addedCount);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error scanning directory: {DirectoryPath}", directoryPath);
                throw;
            }
        }



        /// <summary>
        /// Processes a single manga file and adds it to the database if it doesn't already exist
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <param name="cancellationToken">Optional cancellation token to cancel the operation</param>
        /// <returns>The created manga entity or null if the file was skipped</returns>
        public Task<Manga?> ProcessMangaFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return ProcessMangaFileAsync(filePath, false, false, null, cancellationToken);
        }

        /// <summary>
        /// Processes a single manga file and adds it to the database if it doesn't already exist
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <param name="forceUpdate">Whether to update the manga if it already exists</param>
        /// <param name="deferSave">If true, does not commit new manga to DB (for bulk imports)</param>
        /// <param name="scanRootPath">Optional: The root path from which the scan was initiated. Used for relative path calculations.</param>
        /// <param name="cancellationToken">Optional cancellation token to cancel the operation</param>
        /// <returns>The created manga entity or null if the file was skipped</returns>
        public async Task<Manga?> ProcessMangaFileAsync(string filePath, bool forceUpdate, bool deferSave = false, string? scanRootPath = null, CancellationToken cancellationToken = default)
        {
            var overallStopwatch = Stopwatch.StartNew();
            string? metadataPathHint = null;
            try
            {
                filePath = _fileProcessingHelper.NormalizePath(filePath);
                _logger.LogDebug("[PERF] Processing manga file: {FilePath}", filePath);

                if (!File.Exists(filePath))
                {
                    _logger.LogWarning("File not found: {FilePath}", filePath);
                    return null;
                }

                var fileInfo = new FileInfo(filePath);
                if (fileInfo.Length == 0)
                {
                    _logger.LogError("Zero-byte file detected: {FilePath}", filePath);
                    return null;
                }

                // Check file size and warn if it's large
                const long LARGE_FILE_THRESHOLD = 500 * 1024 * 1024; // 500MB
                if (fileInfo.Length > LARGE_FILE_THRESHOLD)
                {
                    _logger.LogWarning("Processing large file ({Size:N2} MB): {FilePath}",
                        fileInfo.Length / (1024.0 * 1024.0), filePath);

                    // Suggest garbage collection for large files
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                }

                // Check if file is locked/in use
                try
                {
                    using var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                }
                catch (IOException)
                {
                    _logger.LogWarning("File is locked or in use: {FilePath}", filePath);
                    return null;
                }

                var extensionType = FileExtensionHelper.GetFileExtensionType(filePath);
                _logger.LogDebug("File extension type: {ExtensionType}", extensionType);

                // Validate file extension more thoroughly
                var extension = Path.GetExtension(filePath).ToLowerInvariant();
                if (!_options.SupportedExtensions.Contains(extension))
                {
                    _logger.LogWarning("Unsupported file extension: {Extension} for file: {FilePath}", extension, filePath);
                    return null;
                }

                if ((extensionType & FileExtensionType.AllSupported) == 0)
                {
                    _logger.LogDebug("Ignoring unsupported file: {FilePath} with extension type {ExtensionType}", filePath, extensionType);
                    return null;
                }

                // OPTIMIZATION: Check if manga already exists in database by path FIRST to avoid expensive hashing
                var sw = Stopwatch.StartNew();
                _logger.LogDebug("[PERF] Starting DB existence check by path for: {FilePath}", filePath);

                // We use a dummy hash for this initial check - the repo supports finding by path OR hash
                // and will return the actual hash if found by path
                var existingInfoByPath = await _mangaRepository.FindExistingMangaInfoAsync("dummy_hash_for_path_lookup", filePath);

                if (existingInfoByPath != null && existingInfoByPath.Reason == MangaExistenceReason.ExactMatch)
                {
                    // Found by path! Now check if we can trust it without hashing
                    // To do this, we need the stored file size and last modified date from the DB entity
                    var existingMangaDto = await _mangaRepository.GetByIdAsync(existingInfoByPath.MangaId);
                    if (existingMangaDto != null)
                    {
                        // If file size and modified date matches, we assume it's the same file and skip hashing
                        // This is the "Fast Path" for skipping duplicates
                        bool sizeMatches = existingMangaDto.FileSize == fileInfo.Length;
                        // Allow 2 second tolerance for modified date as file systems vary
                        // Use UtcDateTime for safe comparison
                        bool dateMatches = Math.Abs((existingMangaDto.LastModified.UtcDateTime - fileInfo.LastWriteTimeUtc).TotalSeconds) < 2.0;

                        if (sizeMatches && dateMatches && !forceUpdate &&
                            !string.IsNullOrEmpty(existingMangaDto.ThumbnailPath) &&
                            File.Exists(existingMangaDto.ThumbnailPath))
                        {
                            sw.Stop();
                            _logger.LogDebug("[PERF] FAST PATH: Skipping hashing for unchanged file {FilePath}. Total check time: {ElapsedMs}ms", filePath, sw.ElapsedMilliseconds);
                            _logger.LogInformation("Skipping unchanged manga (ID: {MangaId}): {FilePath}", existingInfoByPath.MangaId, filePath);
                            return null;
                        }
                    }
                }

                // If we didn't match via fast path, proceed with hashing
                _logger.LogDebug("[PERF] Starting file hash calculation for: {FilePath}", filePath);
                var fileHash = await _fileProcessingService.CalculateFileHashAsync(filePath);
                sw.Stop();
                _logger.LogDebug("[PERF] File hash calculated in {ElapsedMs}ms: {FileHash}", sw.ElapsedMilliseconds, fileHash);

                // Check cancellation
                cancellationToken.ThrowIfCancellationRequested();

                // Check if manga already exists in database
                sw.Restart();
                _logger.LogDebug("[PERF] Starting DB existence check for: {FileHash}, {FilePath}", fileHash, filePath);
                var existingInfo = await _mangaRepository.FindExistingMangaInfoAsync(fileHash, filePath);
                sw.Stop();
                _logger.LogDebug("[PERF] DB existence check completed in {ElapsedMs}ms. Result: {Result}",
                    sw.ElapsedMilliseconds, existingInfo != null ? $"Found (Reason: {existingInfo.Reason})" : "Not found");

                // Check cancellation
                cancellationToken.ThrowIfCancellationRequested();

                if (existingInfo != null)
                {
                    if (existingInfo.Reason == MangaExistenceReason.ExactMatch ||
                        existingInfo.Reason == MangaExistenceReason.SamePathDifferentHash)
                    {
                        _logger.LogInformation("Found existing manga at path (ID: {MangaId}) - Reason: {Reason}",
                            existingInfo.MangaId, existingInfo.Reason);

                        // Check if we should update (force update OR thumbnail is missing OR content changed OR category missing OR metadata is stale)
                        bool needsThumbnailUpdate = existingInfo.ThumbnailPath == null;
                        bool contentChanged = existingInfo.Reason == MangaExistenceReason.SamePathDifferentHash;
                        bool missingCategory = existingInfo.CategoryId == null;
                        
                        // Metadata (size/time) mismatch can happen even if hash is same (ExactMatch)
                        // We must sync it to prevent infinite scan loops
                        bool metadataStale = existingInfo.ExistingFileSize != fileInfo.Length ||
                                            Math.Abs((fileInfo.LastWriteTimeUtc - existingInfo.ExistingLastModified.GetValueOrDefault().UtcDateTime).TotalSeconds) >= 1.0;

                        if (forceUpdate || needsThumbnailUpdate || contentChanged || missingCategory || metadataStale)
                        {
                            if (needsThumbnailUpdate)
                            {
                                _logger.LogInformation("Thumbnail missing for manga (ID: {MangaId}), regenerating: {FilePath}",
                                    existingInfo.MangaId, filePath);
                            }
                            else if (contentChanged)
                            {
                                _logger.LogInformation("Manga content changed at {FilePath}, updating metadata", filePath);
                            }
                            else if (missingCategory)
                            {
                                _logger.LogInformation("Manga missing category (heal), updating: {FilePath}", filePath);
                            }
                            else if (metadataStale)
                            {
                                _logger.LogInformation("Manga metadata (timestamp/size) stale for ID {MangaId}, syncing: {FilePath}", 
                                    existingInfo.MangaId, filePath);
                            }
                            else
                            {
                                _logger.LogInformation("Updating existing manga (ID: {MangaId}): {FilePath}",
                                    existingInfo.MangaId, filePath);
                            }

                            // Get the full manga entity for updating
                            var existingMangaDto = await _mangaRepository.GetByIdAsync(existingInfo.MangaId);
                            if (existingMangaDto == null)
                            {
                                _logger.LogWarning("Could not retrieve manga with ID {MangaId} from repository", existingInfo.MangaId);
                                return null;
                            }

                            var existingManga = ConvertDtoToEntity(existingMangaDto);

                            // Update metadata and thumbnail
                            sw.Restart();
                            _logger.LogDebug("[PERF] Starting UpdateMangaEntity for: {FilePath}", filePath);
                            var (updatedManga, updatedHint) = await UpdateMangaEntityAsync(existingManga, filePath, fileHash);
                            metadataPathHint = updatedHint;
                            existingManga = updatedManga; // reassign for downstream use
                            sw.Stop();
                            _logger.LogDebug("[PERF] UpdateMangaEntity completed in {ElapsedMs}ms", sw.ElapsedMilliseconds);

                            // Ensure category is updated
                            var category = await ResolveCategoryForPathAsync(filePath, scanRootPath);
                            if (category != null)
                            {
                                if (existingManga.CategoryId != category.CategoryId)
                                {
                                    _logger.LogInformation("Updating category for existing manga {Title}: {OldId} -> {NewId}",
                                        existingManga.Title, existingManga.CategoryId, category.CategoryId);

                                    // Update LastModified on old category (if any) and new category
                                    if (existingManga.CategoryId.HasValue)
                                    {
                                        await _mangaRepository.UpdateCategoryLastModifiedAsync(existingManga.CategoryId.Value);
                                    }
                                    existingManga.CategoryId = category.CategoryId;
                                    await _mangaRepository.UpdateCategoryLastModifiedAsync(category.CategoryId);
                                }
                            }
                            else if (existingManga.CategoryId.HasValue)
                            {
                                // Optional: Move to root if no category found? Or keep existing?
                                // Keeping existing behavior: if Resolve returns null (root), we might want to allow clearing it,
                                // but for safety let's only assign if we FOUND a valid category or if explicitly root.
                                // For now, let's assume if Resolve returns null it means "Root", so we should clear it.
                                _logger.LogInformation("Moving existing manga {Title} to root (clearing CategoryId)", existingManga.Title);

                                // Update LastModified on old category before clearing
                                await _mangaRepository.UpdateCategoryLastModifiedAsync(existingManga.CategoryId.Value);
                                existingManga.CategoryId = null;
                            }

                            // Persist changes
                            _logger.LogDebug("Updating manga in database: {FilePath}", filePath);
                            await UpdateMangaInDatabaseAsync(existingManga, filePath);

                            // Update category LastModified when manga is updated
                            if (existingManga.CategoryId.HasValue)
                            {
                                await _mangaRepository.UpdateCategoryLastModifiedAsync(existingManga.CategoryId.Value);
                            }

                            // Publish thumbnail generation job AND metadata job
                            await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, existingManga.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                            {
                                MangaId = existingManga.MangaId,
                                FilePath = filePath,
                                ForceUpdate = forceUpdate
                            }, cancellationToken);

                            bool hasMetadata = !string.IsNullOrEmpty(metadataPathHint);
                            if (hasMetadata)
                            {
                                await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaMetadata, existingManga.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                                await _publishEndpoint.Publish<IProcessMangaMetadataJob>(new
                                {
                                    MangaId = existingManga.MangaId,
                                    FilePath = filePath,
                                    MetadataPath = metadataPathHint,
                                    ForceUpdate = forceUpdate
                                }, cancellationToken);
                            }

                            overallStopwatch.Stop();
                            _logger.LogDebug("[PERF] *** Total ProcessMangaFileAsync time: {ElapsedMs}ms (Update path) ***", overallStopwatch.ElapsedMilliseconds);
                            _logger.LogInformation("Updated manga (ID: {MangaId}): {Title} ({FilePath})",
                                existingManga.MangaId, existingManga.Title, filePath);
                            return existingManga;
                        }
                        else
                        {
                            overallStopwatch.Stop();
                            _logger.LogDebug("[PERF] *** Total ProcessMangaFileAsync time: {ElapsedMs}ms (Skipped - already exists) ***", overallStopwatch.ElapsedMilliseconds);
                            _logger.LogInformation("Skipping existing manga (ID: {MangaId}): {FilePath}",
                                existingInfo.MangaId, filePath);
                            return null;
                        }
                    }
                    else if (existingInfo.Reason == MangaExistenceReason.SameHashDifferentPath)
                    {
                        var isVerifiedDuplicate = await AreFilesEquivalentBySamplingAsync(
                            filePath,
                            existingInfo.ExistingFilePath,
                            cancellationToken);

                        if (!isVerifiedDuplicate)
                        {
                            _logger.LogWarning(
                                "Hash collision suspected for {FilePath} and {ExistingPath}. Re-hashing current file with full MD5.",
                                filePath,
                                existingInfo.ExistingFilePath);

                            fileHash = await ComputeFullMd5Async(filePath, cancellationToken);
                        }

                        _logger.LogInformation(
                            "Found {MatchKind} content at different path: {FilePath} (matches existing ID: {MangaId}). Creating new entry.",
                            isVerifiedDuplicate ? "duplicate" : "potentially collided",
                            filePath,
                            existingInfo.MangaId);

                        // Create new manga BUT reuse thumbnail from the existing match to optimize
                        sw.Restart();
                        _logger.LogDebug("[PERF] Starting CreateNewMangaEntity (with reused thumbnail) for: {FilePath}", filePath);
                        var thumbnailToReuse = isVerifiedDuplicate ? existingInfo.ThumbnailPath : null;
                        var (newManga, newHint) = await CreateNewMangaEntityAsync(filePath, fileHash, thumbnailToReuse, scanRootPath);
                        metadataPathHint = newHint;
                        sw.Stop();
                        _logger.LogDebug("[PERF] CreateNewMangaEntity completed in {ElapsedMs}ms", sw.ElapsedMilliseconds);

                        // Add manga to database
                        _logger.LogDebug("Adding duplicate manga to database: {FilePath}", filePath);
                        if (deferSave)
                        {
                            overallStopwatch.Stop();
                            _logger.LogDebug("[PERF] *** Total ProcessMangaFileAsync time: {ElapsedMs}ms (New duplicate - deferred save) ***", overallStopwatch.ElapsedMilliseconds);
                            // We lose the hasMetadata flag here for deferred saves, but bulk import handles its own metadata logic usually
                            return newManga;
                        }
                        var result = await AddMangaToDatabaseAsync(newManga, filePath);

                        // Publish thumbnail generation job AND metadata job
                        if (result != null)
                        {
                            await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, result.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                            {
                                MangaId = result.MangaId,
                                FilePath = filePath,
                                ForceUpdate = forceUpdate
                            }, cancellationToken);

                            if (!string.IsNullOrEmpty(metadataPathHint))
                            {
                                await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaMetadata, result.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                                await _publishEndpoint.Publish<IProcessMangaMetadataJob>(new
                                {
                                    MangaId = result.MangaId,
                                    FilePath = filePath,
                                    MetadataPath = metadataPathHint,
                                    ForceUpdate = forceUpdate
                                }, cancellationToken);
                            }
                        }

                        overallStopwatch.Stop();
                        _logger.LogDebug("[PERF] *** Total ProcessMangaFileAsync time: {ElapsedMs}ms (New duplicate) ***", overallStopwatch.ElapsedMilliseconds);
                        return result;
                    }
                }

                sw.Restart();
                _logger.LogDebug("[PERF] Starting CreateNewMangaEntity (brand new) for: {FilePath}", filePath);
                var (brandNewManga, brandNewHint) = await CreateNewMangaEntityAsync(filePath, fileHash, null, scanRootPath);
                metadataPathHint = brandNewHint;
                sw.Stop();
                _logger.LogDebug("[PERF] CreateNewMangaEntity completed in {ElapsedMs}ms", sw.ElapsedMilliseconds);

                // Add manga to database
                _logger.LogDebug("Adding brand new manga to database: {FilePath}", filePath);
                if (deferSave)
                {
                    overallStopwatch.Stop();
                    _logger.LogDebug("[PERF] *** Total ProcessMangaFileAsync time: {ElapsedMs}ms (Brand new - deferred save) ***", overallStopwatch.ElapsedMilliseconds);
                    return brandNewManga;
                }
                var finalResult = await AddMangaToDatabaseAsync(brandNewManga, filePath);

                // Publish thumbnail generation job AND metadata job
                if (finalResult != null)
                {
                    await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, finalResult.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
                    {
                        MangaId = finalResult.MangaId,
                        FilePath = filePath,
                        ForceUpdate = forceUpdate
                    }, cancellationToken);

                    if (!string.IsNullOrEmpty(metadataPathHint))
                    {
                        await _pendingJobService.TryAddPendingJobAsync(JobTypes.ProcessMangaMetadata, finalResult.MangaId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        await _publishEndpoint.Publish<IProcessMangaMetadataJob>(new
                        {
                            MangaId = finalResult.MangaId,
                            FilePath = filePath,
                            MetadataPath = metadataPathHint,
                            ForceUpdate = forceUpdate
                        }, cancellationToken);
                    }
                }

                overallStopwatch.Stop();
                _logger.LogDebug("[PERF] *** Total ProcessMangaFileAsync time: {ElapsedMs}ms (Brand new) ***", overallStopwatch.ElapsedMilliseconds);
                return finalResult;
            }
            catch (Exception ex)
            {
                overallStopwatch.Stop();
                _logger.LogWarning("[PERF] *** Total ProcessMangaFileAsync time before exception: {ElapsedMs}ms ***", overallStopwatch.ElapsedMilliseconds);
                switch (ex)
                {
                    case UnauthorizedAccessException:
                        _logger.LogError(ex, "Access denied to file: {FilePath}", filePath);
                        break;
                    case PathTooLongException:
                        _logger.LogError(ex, "File path too long: {FilePath}", filePath);
                        break;
                    case InvalidDataException:
                        _logger.LogError(ex, "Invalid file format: {FilePath}", filePath);
                        break;
                    case OperationCanceledException:
                        _logger.LogInformation("Operation cancelled while processing file: {FilePath}", filePath);
                        throw; // Rethrow cancellation to handle it properly up the chain
                    default:
                        _logger.LogError(ex, "Error processing file: {FilePath}", filePath);
                        break;
                }
                return null;
            }
        }

        /// <summary>
        /// Updates an existing manga entity with new information
        /// </summary>
        /// <param name="manga">The manga entity to update</param>
        /// <param name="filePath">The path to the manga file</param>
        /// <param name="fileHash">The hash of the manga file</param>
        /// <returns>The updated manga entity and a flag indicating if metadata is present</returns>
        private async Task<(Manga Manga, string? MetadataPath)> UpdateMangaEntityAsync(Manga manga, string filePath, string fileHash)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _logger.LogDebug("[PERF] UpdateMangaEntity: Starting update for {Title} (ID: {MangaId})", manga.Title, manga.MangaId);

            // Update basic properties
            manga.FilePath = filePath;
            manga.FileHash = fileHash;
            manga.FileSize = new FileInfo(filePath).Length;
            manga.LastModified = new FileInfo(filePath).LastWriteTimeUtc;
            manga.DateUpdated = DateTime.UtcNow;

            // OPTIMIZATION: Use single-pass analysis for both page count and metadata discovery
            var analysisSw = System.Diagnostics.Stopwatch.StartNew();
            var (pageCount, metadataPath) = await _archiveService.AnalyzeArchiveAsync(filePath);
            analysisSw.Stop();

            manga.TotalPages = pageCount;
            _logger.LogDebug("[PERF] UpdateMangaEntity: AnalyzeArchiveAsync completed in {ElapsedMs}ms. Metadata found: {HasMetadata}",
                analysisSw.ElapsedMilliseconds, !string.IsNullOrEmpty(metadataPath));

            // Initialize collections if needed
            manga.MangaArtists ??= [];

            if (!string.IsNullOrEmpty(metadataPath))
            {
                _logger.LogDebug("Metadata found in archive (update), marking for deferred extraction: {FilePath}", filePath);
            }

            sw.Stop();
            _logger.LogDebug("[PERF] UpdateMangaEntity: *** Total update time: {ElapsedMs}ms ***", sw.ElapsedMilliseconds);
            return (manga, metadataPath);
        }

        /// <summary>
        /// Updates an existing manga entity in the database
        /// </summary>
        /// <param name="manga">The manga entity to update</param>
        /// <param name="filePath">The file path for logging purposes</param>
        /// <returns>The updated manga entity or null if the update failed</returns>
        private async Task<Manga?> UpdateMangaInDatabaseAsync(Manga manga, string filePath)
        {
            try
            {
                _logger.LogDebug("Before UpdateAsync call for manga: {Title}, FilePath: {FilePath}, Tags: {TagCount}, Series: {SeriesCount}, Groups: {GroupCount}, Artists: {ArtistCount}",
                    manga.Title,
                    manga.FilePath,
                    manga.MangaTags?.Count ?? 0,
                    manga.MangaSeries?.Count ?? 0,
                    manga.MangaGroups?.Count ?? 0,
                    manga.MangaArtists?.Count ?? 0);

                await _mangaRepository.UpdateAsync(manga);
                _logger.LogDebug("After UpdateAsync call");

                _logger.LogInformation("Updated manga (ID: {MangaId}): {Title} ({FilePath})",
                    manga.MangaId, manga.Title, filePath);
                return manga;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating manga in database: {FilePath}", filePath);
                return null;
            }
        }

        /// <summary>
        /// Extracts metadata for a specific manga (deferred job)
        /// </summary>
        public async Task ExtractMetadataForMangaAsync(int mangaId, string? filePath = null, bool forceUpdate = false, string? metadataPath = null)
        {
            var mangaDto = await _mangaRepository.GetByIdAsync(mangaId, true);
            if (mangaDto == null)
            {
                _logger.LogWarning("Manga with ID {MangaId} not found for metadata extraction", mangaId);
                return;
            }

            // Convert to entity to use existing helper methods
            var manga = ConvertDtoToEntity(mangaDto);

            if (string.IsNullOrEmpty(manga.FilePath))
            {
                _logger.LogWarning("Manga with ID {MangaId} has no file path for metadata extraction", mangaId);
                return;
            }

            try
            {
                await ExtractMetadataFromArchiveAsync(manga.FilePath, manga, metadataPath);

                // Save changes
                await UpdateMangaInDatabaseAsync(manga, manga.FilePath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing metadata for manga {MangaId}", mangaId);
                throw;
            }
        }

        /// <param name="filePath">The path to the archive file</param>
        /// <param name="manga">The manga entity to update with metadata</param>
        /// <param name="metadataEntryPath">The optional path to the metadata file in the archive (hint)</param>
        private async Task ExtractMetadataFromArchiveAsync(string filePath, Manga manga, string? metadataEntryPath = null)
        {
            try
            {
                _logger.LogDebug("Starting metadata extraction from archive: {FilePath}", filePath);

                // Check if the file is an archive
                if (!FileExtensionHelper.IsArchive(filePath))
                {
                    _logger.LogWarning("File is not an archive: {FilePath}", filePath);
                    return;
                }

                // Find metadata file if not provided as a hint
                if (string.IsNullOrEmpty(metadataEntryPath))
                {
                    _logger.LogDebug("No metadata path hint provided, searching in archive: {FilePath}", filePath);
                    metadataEntryPath = _archiveService.FindMetadataFile(filePath);
                }
                else
                {
                    _logger.LogDebug("Using provided metadata path hint: {MetadataPath}", metadataEntryPath);
                }

                if (string.IsNullOrEmpty(metadataEntryPath))
                {
                    _logger.LogDebug("No metadata file found in archive: {FilePath}", filePath);
                    return;
                }

                _logger.LogDebug("Found metadata file in archive: {MetadataPath}", metadataEntryPath);

                // Extract the metadata file
                using var entryStream = await _archiveService.ExtractEntryAsync(filePath, metadataEntryPath);
                if (entryStream == null)
                {
                    _logger.LogWarning("Failed to extract metadata entry '{MetadataPath}' from archive: {FilePath}", metadataEntryPath, filePath);
                    return;
                }
                var fileExtension = Path.GetExtension(metadataEntryPath);

                // Read the metadata
                var metadata = await _mangaMetadataReader.ReadMetadataAsync(entryStream, fileExtension);

                if (metadata.Count > 0)
                {
                    _logger.LogDebug("Extracted {Count} metadata items from archive: {FilePath}", metadata.Count, filePath);
                    _logger.LogDebug("Metadata keys: {Keys}", string.Join(", ", metadata.Keys));

                    // Apply metadata to manga entity - archive metadata has higher priority than filename metadata
                    await ApplyMetadataToMangaAsync(metadata, manga);

                    // Add tags
                    if (metadata.TryGetValue(MetadataKeyHelper.GetStringFromMetadataKey(MetadataKeyType.Tags), out var tagsObj) && tagsObj is List<string> tagsList)
                    {
                        _logger.LogDebug("Found {Count} tags in metadata for: {FilePath}", tagsList.Count, filePath);

                        foreach (var tag in tagsList)
                        {
                            string tagName = tag;
                            string? prefix = null;

                            // Check if tag has a prefix (e.g., "artist:name")
                            if (tag.Contains(':'))
                            {
                                var parts = tag.Split(':', 2);
                                prefix = parts[0];
                                tagName = parts[1];
                                _logger.LogDebug("Tag with prefix: {Prefix}:{TagName}", prefix, tagName);
                            }
                            else
                            {
                                _logger.LogDebug("Tag without prefix: {TagName}", tagName);
                            }

                            await AddTagToMangaAsync(manga, tagName, prefix);
                        }
                    }
                    else
                    {
                        _logger.LogDebug("No tags found in metadata for: {FilePath}", filePath);
                    }
                }
                else
                {
                    _logger.LogDebug("No metadata found in archive: {FilePath}", filePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting metadata from archive: {FilePath}", filePath);
            }
        }

        /// <summary>
        /// Applies metadata to a manga entity
        /// </summary>
        /// <param name="metadata">The metadata dictionary</param>
        /// <param name="manga">The manga entity to update</param>
        private async Task ApplyMetadataToMangaAsync(Dictionary<string, object> metadata, Manga manga)
        {
            if (metadata == null || metadata.Count == 0)
            {
                _logger.LogDebug("No metadata to apply to manga entity");
                return;
            }

            _logger.LogDebug("Applying metadata to manga entity: {Count} fields", metadata.Count);

            // Debug the input keys to help diagnose issues
            _logger.LogDebug("Metadata keys: {Keys}", string.Join(", ", metadata.Keys));

            foreach (var kvp in metadata)
            {
                _logger.LogDebug("Processing metadata key: {Key} = {Value}", kvp.Key, kvp.Value);

                // Special case handling for the exact keys used in tests
                if (string.Equals(kvp.Key, "source_url", StringComparison.OrdinalIgnoreCase))
                {
                    if (kvp.Value is string sourceUrl)
                    {
                        _logger.LogDebug("Special case: Setting source URL: {SourceUrl}", sourceUrl);
                        manga.SourceUrl = sourceUrl;
                    }
                    continue;
                }
                else if (string.Equals(kvp.Key, "view_count", StringComparison.OrdinalIgnoreCase))
                {
                    if (kvp.Value is int viewCount)
                    {
                        _logger.LogDebug("Special case: Setting view count: {ViewCount}", viewCount);
                        manga.ViewCount = viewCount;
                    }
                    else if (kvp.Value != null)
                    {
                        try
                        {
                            manga.ViewCount = Convert.ToInt32(kvp.Value, CultureInfo.InvariantCulture);
                            _logger.LogDebug("Special case: Converted view count: {ViewCount}", manga.ViewCount);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning("Failed to convert view_count value: {Value}, Error: {Error}",
                                kvp.Value, ex.Message);
                        }
                    }
                    continue;
                }
                else if (string.Equals(kvp.Key, "search_count", StringComparison.OrdinalIgnoreCase))
                {
                    if (kvp.Value is int searchCount)
                    {
                        _logger.LogDebug("Special case: Setting search count: {SearchCount}", searchCount);
                        manga.SearchCount = searchCount;
                    }
                    else if (kvp.Value != null)
                    {
                        try
                        {
                            manga.SearchCount = Convert.ToInt32(kvp.Value, CultureInfo.InvariantCulture);
                            _logger.LogDebug("Special case: Converted search count: {SearchCount}", manga.SearchCount);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning("Failed to convert search_count value: {Value}, Error: {Error}",
                                kvp.Value, ex.Message);
                        }
                    }
                    continue;
                }
                else if (string.Equals(kvp.Key, "last_viewed", StringComparison.OrdinalIgnoreCase))
                {
                    if (kvp.Value is DateTime lastViewedDate)
                    {
                        _logger.LogDebug("Special case: Setting last viewed: {LastViewed}", lastViewedDate);
                        manga.LastViewed = lastViewedDate;
                    }
                    else if (kvp.Value is DateTimeOffset lastViewedOffset)
                    {
                        _logger.LogDebug("Special case: Setting last viewed from offset: {LastViewed}", lastViewedOffset);
                        manga.LastViewed = lastViewedOffset.DateTime;
                    }
                    else if (kvp.Value != null)
                    {
                        try
                        {
                            manga.LastViewed = Convert.ToDateTime(kvp.Value, CultureInfo.InvariantCulture);
                            _logger.LogDebug("Special case: Converted last viewed: {LastViewed}", manga.LastViewed);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning("Failed to convert last_viewed value: {Value}, Error: {Error}",
                                kvp.Value, ex.Message);
                        }
                    }
                    continue;
                }
                else if (string.Equals(kvp.Key, "last_searched", StringComparison.OrdinalIgnoreCase))
                {
                    if (kvp.Value is DateTime lastSearchedDate)
                    {
                        _logger.LogDebug("Special case: Setting last searched: {LastSearched}", lastSearchedDate);
                        manga.LastSearched = lastSearchedDate;
                    }
                    else if (kvp.Value is DateTimeOffset lastSearchedOffset)
                    {
                        _logger.LogDebug("Special case: Setting last searched from offset: {LastSearched}", lastSearchedOffset);
                        manga.LastSearched = lastSearchedOffset.DateTime;
                    }
                    else if (kvp.Value != null)
                    {
                        try
                        {
                            manga.LastSearched = Convert.ToDateTime(kvp.Value, CultureInfo.InvariantCulture);
                            _logger.LogDebug("Special case: Converted last searched: {LastSearched}", manga.LastSearched);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning("Failed to convert last_searched value: {Value}, Error: {Error}",
                                kvp.Value, ex.Message);
                        }
                    }
                    continue;
                }

                var metadataKey = MetadataKeyHelper.GetMetadataKeyFromString(kvp.Key);

                switch (metadataKey)
                {
                    case MetadataKeyType.Title:
                        if (kvp.Value is string title && !string.IsNullOrEmpty(title))
                        {
                            _logger.LogDebug("Setting title from metadata: {Title}", title);
                            manga.Title = title;
                        }
                        break;

                    case MetadataKeyType.Artist:
                        if (kvp.Value is string artistStr && !string.IsNullOrEmpty(artistStr))
                        {
                            _logger.LogDebug("Processing artists from metadata: {Artists}", artistStr);

                            // Split artist names and trim whitespace
                            List<string> artistNames = [.. artistStr.Split(',')
                                .Select(a => a.Trim())
                                .Where(a => !string.IsNullOrEmpty(a))];

                            // Initialize MangaArtists collection if needed
                            manga.MangaArtists ??= [];

                            foreach (var artistName in artistNames)
                            {
                                // Check if artist already exists (case-insensitive)
                                var existingArtist = manga.MangaArtists.FirstOrDefault(a =>
                                    a.Artist?.Name?.Equals(artistName, StringComparison.OrdinalIgnoreCase) == true);

                                if (existingArtist != null)
                                {
                                    _logger.LogDebug("Artist already exists: {ArtistName}", artistName);
                                    continue;
                                }

                                // Try to get existing artist from repository
                                var artist = await _mangaRepository.GetArtistByNameAsync(artistName);

                                _logger.LogDebug("Adding new artist: {ArtistName}", artistName);
                                manga.MangaArtists.Add(new MangaArtist
                                {
                                    Artist = artist ?? new Artist { Name = artistName }
                                });
                            }
                        }
                        break;

                    case MetadataKeyType.Magazine:
                        if (kvp.Value is string magazineName)
                        {
                            _logger.LogDebug("Processing magazine: {Magazine}", magazineName);
                            manga.MangaMagazines ??= new List<MangaMagazine>();
                            var existingMagazine = await _mangaRepository.GetMagazineByNameAsync(magazineName);

                            if (existingMagazine != null)
                            {
                                _logger.LogDebug("Found existing magazine: {Magazine} (ID: {MagazineId})",
                                    existingMagazine.Name, existingMagazine.MagazineId);
                            }
                            else
                            {
                                _logger.LogDebug("Creating new magazine: {Magazine}", magazineName);
                            }

                            manga.MangaMagazines.Add(new MangaMagazine
                            {
                                Magazine = existingMagazine ?? new Magazine { Name = magazineName }
                            });
                        }
                        break;

                    case MetadataKeyType.SourceUrl:
                        if (kvp.Value is string sourceUrl)
                        {
                            _logger.LogDebug("Setting source URL: {SourceUrl}", sourceUrl);
                            manga.SourceUrl = sourceUrl;
                            // When setting source_url directly, don't automatically set the Source property
                        }
                        break;

                    case MetadataKeyType.Url:
                        if (kvp.Value is string url)
                        {
                            _logger.LogDebug("Setting URL: {URL}", url);
                            manga.URL = url;
                        }
                        break;

                    case MetadataKeyType.Source:
                        if (kvp.Value is string source)
                        {
                            _logger.LogDebug("Setting source: {Source}", source);
                            manga.SourceUrl = source;
                            manga.Source = ExtractSiteName(source);
                            _logger.LogDebug("Extracted site name: {SiteName}", manga.Source);
                        }
                        break;

                    case MetadataKeyType.Publisher:
                        if (kvp.Value is string publisher)
                        {
                            _logger.LogDebug("Setting publisher: {Publisher}", publisher);
                            manga.Publisher = publisher;
                        }
                        break;

                    case MetadataKeyType.Description:
                        if (kvp.Value is string description)
                        {
                            _logger.LogDebug("Setting description: {Description}",
                                description.Length > 50 ? string.Concat(description.AsSpan(0, 50), "...") : description);
                            manga.Description = description;
                        }
                        break;

                    case MetadataKeyType.Parody:
                        if (kvp.Value is string parodies)
                        {
                            manga.Parodies = [.. parodies.Split(',').Select(s => s.Trim())];
                        }
                        break;

                    case MetadataKeyType.Authors:
                        if (kvp.Value is string authorNames)
                        {
                            manga.MangaAuthors ??= new List<MangaAuthor>();
                            foreach (var authorName in authorNames.Split(',').Select(s => s.Trim()))
                            {
                                // Skip if this author is already in the collection
                                if (manga.MangaAuthors.Any(a => string.Equals(a.Author?.Name, authorName, StringComparison.OrdinalIgnoreCase)))
                                {
                                    _logger.LogDebug("Author already exists in collection: {Author}", authorName);
                                    continue;
                                }

                                var existingAuthor = await _mangaRepository.GetAuthorByNameAsync(authorName);

                                manga.MangaAuthors.Add(new MangaAuthor
                                {
                                    Author = existingAuthor ?? new Author { Name = authorName }
                                });
                            }
                        }
                        break;

                    case MetadataKeyType.Characters:
                        if (kvp.Value is string characters)
                        {
                            manga.Characters = [.. characters.Split(',').Select(s => s.Trim())];
                        }
                        break;

                    case MetadataKeyType.Group:
                        if (kvp.Value is string groupName)
                        {
                            manga.MangaGroups ??= [];

                            // Skip if this group is already in the collection
                            if (manga.MangaGroups.Any(g => string.Equals(g.Group?.Name, groupName, StringComparison.OrdinalIgnoreCase)))
                            {
                                _logger.LogDebug("Group already exists in collection: {Group}", groupName);
                                continue;
                            }

                            var existingGroup = await _mangaRepository.GetGroupByNameAsync(groupName);

                            manga.MangaGroups.Add(new MangaGroup
                            {
                                Group = existingGroup ?? new MangaReaderAPI.Data.Models.Group { Name = groupName }
                            });
                        }
                        break;

                    case MetadataKeyType.Event:
                        if (kvp.Value is string eventName)
                        {
                            manga.MangaEvents ??= [];
                            var existingEvent = await _mangaRepository.GetEventByNameAsync(eventName);

                            manga.MangaEvents.Add(new MangaEvent
                            {
                                Event = existingEvent ?? new MangaReaderAPI.Data.Models.Event { Name = eventName }
                            });
                        }
                        break;

                    case MetadataKeyType.Series:
                        if (kvp.Value is string seriesNames)
                        {
                            manga.MangaSeries ??= [];

                            foreach (var seriesName in seriesNames.Split(',').Select(s => s.Trim()))
                            {
                                // Skip if this series is already in the collection
                                if (manga.MangaSeries.Any(s => string.Equals(s.Series?.Name, seriesName, StringComparison.OrdinalIgnoreCase)))
                                {
                                    _logger.LogDebug("Series already exists in collection: {Series}", seriesName);
                                    continue;
                                }

                                var existingSeries = await _mangaRepository.GetSeriesByNameAsync(seriesName);

                                manga.MangaSeries.Add(new MangaSeries
                                {
                                    Series = existingSeries ?? new Series { Name = seriesName }
                                });
                            }
                        }
                        break;

                    case MetadataKeyType.Language:
                        if (kvp.Value is string language)
                        {
                            manga.Language = language;
                        }
                        break;

                    case MetadataKeyType.ViewCount:
                        if (kvp.Value is int viewCount)
                        {
                            manga.ViewCount = viewCount;
                        }
                        else if (kvp.Value is long longViewCount)
                        {
                            manga.ViewCount = (int)longViewCount;
                        }
                        else if (kvp.Value is string viewCountStr && int.TryParse(viewCountStr, out int parsedViewCount))
                        {
                            manga.ViewCount = parsedViewCount;
                        }
                        else if (kvp.Value != null)
                        {
                            // Try to convert any other numeric types
                            try
                            {
                                manga.ViewCount = Convert.ToInt32(kvp.Value, CultureInfo.InvariantCulture);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning("Failed to convert view_count value: {Value}, Error: {Error}",
                                    kvp.Value, ex.Message);
                            }
                        }
                        break;

                    case MetadataKeyType.SearchCount:
                        if (kvp.Value is int searchCount)
                        {
                            manga.SearchCount = searchCount;
                        }
                        else if (kvp.Value is long longSearchCount)
                        {
                            manga.SearchCount = (int)longSearchCount;
                        }
                        else if (kvp.Value is string searchCountStr && int.TryParse(searchCountStr, out int parsedSearchCount))
                        {
                            manga.SearchCount = parsedSearchCount;
                        }
                        else if (kvp.Value != null)
                        {
                            // Try to convert any other numeric types
                            try
                            {
                                manga.SearchCount = Convert.ToInt32(kvp.Value, CultureInfo.InvariantCulture);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning("Failed to convert search_count value: {Value}, Error: {Error}",
                                    kvp.Value, ex.Message);
                            }
                        }
                        break;

                    case MetadataKeyType.LastViewed:
                        if (kvp.Value is DateTime lastViewedDate)
                        {
                            manga.LastViewed = lastViewedDate;
                        }
                        else if (kvp.Value is DateTimeOffset lastViewedOffset)
                        {
                            manga.LastViewed = lastViewedOffset.DateTime;
                        }
                        else if (kvp.Value is string lastViewedStr && DateTime.TryParse(lastViewedStr, out DateTime parsedLastViewed))
                        {
                            manga.LastViewed = parsedLastViewed;
                        }
                        else if (kvp.Value != null)
                        {
                            try
                            {
                                manga.LastViewed = Convert.ToDateTime(kvp.Value, CultureInfo.InvariantCulture);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning("Failed to convert last_viewed value: {Value}, Error: {Error}",
                                    kvp.Value, ex.Message);
                            }
                        }
                        break;

                    case MetadataKeyType.LastSearched:
                        if (kvp.Value is DateTime lastSearchedDate)
                        {
                            manga.LastSearched = lastSearchedDate;
                        }
                        else if (kvp.Value is DateTimeOffset lastSearchedOffset)
                        {
                            manga.LastSearched = lastSearchedOffset.DateTime;
                        }
                        else if (kvp.Value is string lastSearchedStr && DateTime.TryParse(lastSearchedStr, out DateTime parsedLastSearched))
                        {
                            manga.LastSearched = parsedLastSearched;
                        }
                        else if (kvp.Value != null)
                        {
                            try
                            {
                                manga.LastSearched = Convert.ToDateTime(kvp.Value, CultureInfo.InvariantCulture);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning("Failed to convert last_searched value: {Value}, Error: {Error}",
                                    kvp.Value, ex.Message);
                            }
                        }
                        break;

                    default:
                        _logger.LogDebug("Ignoring unknown metadata key: {Key}", kvp.Key);
                        break;
                }
            }

            _logger.LogDebug("Finished applying metadata to manga entity: {Title}", manga.Title);
        }

        /// <summary>
        /// Extracts the site name from a URL
        /// </summary>
        /// <param name="url">The URL</param>
        /// <returns>The site name</returns>
        private static string ExtractSiteName(string url)
        {
            try
            {
                var uri = new Uri(url);
                var host = uri.Host.Replace("www.", "");

                // Extract just the domain name without the TLD (top-level domain)
                int lastDotIndex = host.LastIndexOf('.');
                if (lastDotIndex > 0)
                {
                    return host.AsSpan(0, lastDotIndex).ToString();
                }

                return host;
            }
            catch
            {
                return url;
            }
        }

        /// <summary>
        /// Converts a MangaDTO to a Manga entity, properly handling all related entities
        /// </summary>
        /// <param name="dto">The MangaDTO to convert</param>
        /// <returns>A Manga entity with all related entities properly set</returns>
        private static Manga ConvertDtoToEntity(MangaDTO dto)
        {
            var entity = new Manga
            {
                MangaId = dto.MangaId,
                Title = dto.Title,
                FilePath = dto.FilePath,
                FileHash = dto.FileHash,
                FileSize = dto.FileSize,
                DateAdded = dto.DateAdded,
                DateUpdated = dto.DateUpdated,
                DateRead = dto.DateRead,
                DateCompleted = dto.DateCompleted,
                Rating = dto.Rating,
                Status = dto.Status,
                Source = dto.Source,
                SourceId = dto.SourceId,
                SourceUrl = dto.SourceUrl,
                URL = dto.URL,
                TotalPages = dto.TotalPages,
                ExternalUrl = dto.ExternalUrl,
                Language = dto.Language,
                Characters = dto.Characters,
                ThumbnailPath = dto.ThumbnailPath,
                ThumbnailLastModified = dto.ThumbnailLastModified,
                Locations = dto.Locations,
                CreatedAt = dto.CreatedAt,
                LastModified = dto.LastModified,
                PublishedOn = dto.PublishedOn,
                ViewCount = dto.ViewCount,
                SearchCount = dto.SearchCount,
                LastViewed = dto.LastViewed,
                LastSearched = dto.LastSearched,
                Description = dto.Description,
                Publisher = dto.Publisher,
                Parodies = dto.Parodies,
                PublicationDate = dto.PublicationDate,
                // API tracking fields
                IsApiProcessed = dto.IsApiProcessed,
                LastApiProcessed = dto.LastApiProcessed,
                ApiSource = dto.ApiSource,
                ApiProcessingFailed = dto.ApiProcessingFailed,
                ApiProcessingError = dto.ApiProcessingError
            };

            // Handle MangaTags
            if (dto.MangaTags != null && dto.MangaTags.Count > 0)
            {
                entity.MangaTags = [.. dto.MangaTags.Select(t => new MangaTag
                {
                    MangaId = t.MangaId,
                    TagId = t.TagId,
                    Tag = new Tag { TagId = t.TagId, TagName = t.TagName, Prefix = t.Prefix }
                })];
            }
            else
            {
                entity.MangaTags = [];
            }

            // Handle MangaAuthors
            if (dto.MangaAuthors != null && dto.MangaAuthors.Count > 0)
            {
                entity.MangaAuthors = [.. dto.MangaAuthors.Select(a => new MangaAuthor
                {
                    MangaId = a.MangaId,
                    AuthorId = a.AuthorId,
                    Author = new Author { AuthorId = a.AuthorId, Name = a.Name, Description = a.Description }
                })];
            }
            else
            {
                entity.MangaAuthors = [];
            }

            // Handle MangaArtists
            if (dto.MangaArtists != null && dto.MangaArtists.Count > 0)
            {
                entity.MangaArtists = [.. dto.MangaArtists.Select(a => new MangaArtist
                {
                    MangaId = a.MangaId,
                    ArtistId = a.ArtistId,
                    Artist = new Artist { ArtistId = a.ArtistId, Name = a.Name, Description = a.Description }
                })];
            }
            else
            {
                entity.MangaArtists = [];
            }

            // Handle MangaGroups
            if (dto.MangaGroups != null && dto.MangaGroups.Count > 0)
            {
                entity.MangaGroups = [.. dto.MangaGroups.Select(g => new MangaGroup
                {
                    MangaId = g.MangaId,
                    GroupId = g.GroupId,
                    Group = new MangaReaderAPI.Data.Models.Group { Id = g.GroupId, Name = g.Name }
                })];
            }
            else
            {
                entity.MangaGroups = [];
            }

            // Handle MangaSeries
            if (dto.MangaSeries != null && dto.MangaSeries.Count > 0)
            {
                entity.MangaSeries = [.. dto.MangaSeries.Select(s => new MangaSeries
                {
                    MangaId = s.MangaId,
                    SeriesId = s.SeriesId,
                    Series = new Series { SeriesId = s.SeriesId, Name = s.Name }
                })];
            }
            else
            {
                entity.MangaSeries = [];
            }

            // Handle MangaEvents
            if (dto.MangaEvents != null && dto.MangaEvents.Count > 0)
            {
                entity.MangaEvents = [.. dto.MangaEvents.Select(e => new MangaEvent
                {
                    MangaId = e.MangaId,
                    EventId = e.EventId,
                    Event = new MangaReaderAPI.Data.Models.Event { EventId = e.EventId, Name = e.Name }
                })];
            }
            else
            {
                entity.MangaEvents = [];
            }

            // Handle MangaMagazines
            if (dto.MangaMagazines != null && dto.MangaMagazines.Count > 0)
            {
                entity.MangaMagazines = [.. dto.MangaMagazines.Select(m => new MangaMagazine
                {
                    MangaId = m.MangaId,
                    MagazineId = m.MagazineId,
                    Magazine = new Magazine { MagazineId = m.MagazineId, Name = m.Name }
                })];
            }
            else
            {
                entity.MangaMagazines = [];
            }

            // Handle MangaPages
            if (dto.MangaPages != null && dto.MangaPages.Count > 0)
            {
                entity.MangaPages = [.. dto.MangaPages.Select(p => new MangaPage
                {
                    MangaPageId = p.MangaPageId,
                    MangaId = p.MangaId,
                    PageNumber = p.PageNumber ?? 0,
                    PageImagePath = p.PageImagePath,
                    ThumbnailImagePath = p.ThumbnailImagePath
                })];
            }
            else
            {
                entity.MangaPages = [];
            }

            return entity;
        }

        private static async Task<string> ComputeFullMd5Async(string filePath, CancellationToken cancellationToken)
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 262144,
                useAsync: true);

#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
            var hashBytes = await MD5.HashDataAsync(stream, cancellationToken);
#pragma warning restore CA5351
            return Convert.ToHexStringLower(hashBytes);
        }

        private static async Task<bool> AreFilesEquivalentBySamplingAsync(string filePathA, string filePathB, CancellationToken cancellationToken)
        {
            if (!File.Exists(filePathA) || !File.Exists(filePathB))
            {
                return false;
            }

            var infoA = new FileInfo(filePathA);
            var infoB = new FileInfo(filePathB);
            if (infoA.Length != infoB.Length)
            {
                return false;
            }

            const int sampleSize = 256 * 1024; // 256KB
            var length = infoA.Length;
            var offsets = new[]
            {
                0L,
                Math.Max(0L, (length / 2) - (sampleSize / 2)),
                Math.Max(0L, length - sampleSize)
            }.Distinct().OrderBy(x => x);

            await using var streamA = new FileStream(filePathA, FileMode.Open, FileAccess.Read, FileShare.Read, sampleSize, useAsync: true);
            await using var streamB = new FileStream(filePathB, FileMode.Open, FileAccess.Read, FileShare.Read, sampleSize, useAsync: true);
            var bufferA = new byte[sampleSize];
            var bufferB = new byte[sampleSize];

            foreach (var offset in offsets)
            {
                cancellationToken.ThrowIfCancellationRequested();

                streamA.Seek(offset, SeekOrigin.Begin);
                streamB.Seek(offset, SeekOrigin.Begin);

                var bytesToRead = (int)Math.Min(sampleSize, length - offset);
                var readA = await ReadExactAsync(streamA, bufferA, bytesToRead, cancellationToken);
                var readB = await ReadExactAsync(streamB, bufferB, bytesToRead, cancellationToken);

                if (readA != readB)
                {
                    return false;
                }

                if (!bufferA.AsSpan(0, readA).SequenceEqual(bufferB.AsSpan(0, readB)))
                {
                    return false;
                }
            }

            return true;
        }

        private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, int bytesToRead, CancellationToken cancellationToken)
        {
            var totalRead = 0;
            while (totalRead < bytesToRead)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(totalRead, bytesToRead - totalRead), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
            }

            return totalRead;
        }

        /// <summary>
        /// Extracts metadata from a filename (e.g., [Artist] Title)
        /// </summary>
        private async Task ExtractMetadataFromFilenameAsync(Manga manga, string fileName)
        {
            // Remove extension
            var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
            if (string.IsNullOrWhiteSpace(nameWithoutExt)) return;

            // Regex to find content inside [], (), {}
            var matches = Regex.Matches(nameWithoutExt, @"[\[\(\{]([^\]\)\}]*)[\]\)\}]");

            var title = nameWithoutExt;
            foreach (Match match in matches)
            {
                var content = match.Groups[1].Value.Trim();
                if (string.IsNullOrWhiteSpace(content)) continue;

                // Remove the match from the title
                title = title.Replace(match.Value, "", StringComparison.OrdinalIgnoreCase).Trim();

                // Process the content
                // Heuristic: If it has a prefix like "artist:", "group:", etc.
                if (content.Contains(':'))
                {
                    var parts = content.Split(':', 2);
                    var prefix = parts[0].Trim();
                    var value = parts[1].Trim();
                    await AddTagToMangaAsync(manga, value, prefix);
                }
                else
                {
                    // No prefix, assume artist for brackets [] and group/circle for parentheses ()
                    if (match.Value.StartsWith('['))
                    {
                        // Split by comma for multiple artists in one set of brackets
                        foreach (var artist in content.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()))
                        {
                            await AddTagToMangaAsync(manga, artist, "artist");
                        }
                    }
                    else if (match.Value.StartsWith('('))
                    {
                        await AddTagToMangaAsync(manga, content, "group");
                    }
                    else
                    {
                        await AddTagToMangaAsync(manga, content, "tag");
                    }
                }
            }

            // Cleanup title (remove extra spaces and underscores)
            title = Regex.Replace(title, @"\s+", " ").Trim();
            title = title.Replace("_", " ", StringComparison.OrdinalIgnoreCase).Trim();

            if (!string.IsNullOrWhiteSpace(title))
            {
                manga.Title = title;
            }
        }

        /// <summary>
        /// Adds a tag to a manga entity
        /// </summary>
        /// <param name="manga">The manga entity</param>
        /// <param name="tagName">The tag name</param>
        /// <param name="prefix">Optional tag prefix</param>
        private async Task AddTagToMangaAsync(Manga manga, string tagName, string? prefix = null)
        {
            if (string.IsNullOrWhiteSpace(tagName))
                return;

            // Initialize collections if needed
            manga.MangaTags ??= [];

            // Add the tag
            manga.MangaTags.Add(new MangaTag
            {
                Tag = new Tag { TagName = tagName, Prefix = prefix }
            });

            // Handle special prefixes
            if (!string.IsNullOrEmpty(prefix))
            {
                if (prefix.Equals("artist", StringComparison.OrdinalIgnoreCase))
                {
                    manga.MangaArtists ??= [];

                    // Check if artist already exists (case-insensitive)
                    var existingArtist = manga.MangaArtists.FirstOrDefault(a =>
                        a.Artist?.Name?.Equals(tagName, StringComparison.OrdinalIgnoreCase) == true);

                    if (existingArtist == null)
                    {
                        // Try to get existing artist from repository
                        var artist = await _mangaRepository.GetArtistByNameAsync(tagName);

                        manga.MangaArtists.Add(new MangaArtist
                        {
                            Artist = artist ?? new Artist { Name = tagName }
                        });
                    }
                }
                else if (prefix.Equals("group", StringComparison.OrdinalIgnoreCase))
                {
                    manga.MangaGroups ??= [];
                    manga.MangaGroups.Add(new MangaGroup
                    {
                        Group = new MangaReaderAPI.Data.Models.Group { Name = tagName }
                    });
                }
                else if (prefix.Equals("series", StringComparison.OrdinalIgnoreCase))
                {
                    manga.MangaSeries ??= [];
                    manga.MangaSeries.Add(new MangaSeries
                    {
                        Series = new Series { Name = tagName }
                    });
                }
                else if (prefix.Equals("event", StringComparison.OrdinalIgnoreCase))
                {
                    manga.MangaEvents ??= [];
                    manga.MangaEvents.Add(new MangaEvent
                    {
                        Event = new MangaReaderAPI.Data.Models.Event { Name = tagName }
                    });
                }
            }
        }

        /// <summary>
        /// Creates a new manga entity
        /// </summary>
        private async Task<(Manga Manga, string? MetadataPath)> CreateNewMangaEntityAsync(string filePath, string fileHash, string? reusedThumbnailPath = null, string? scanRootPath = null)
        {
            _logger.LogDebug("Creating new manga: {FilePath}", filePath);

            // Extract metadata from filename first
            _logger.LogDebug("Extracting metadata from filename: {FilePath}", filePath);
            var mangaTitle = Path.GetFileNameWithoutExtension(filePath);
            _logger.LogDebug("Using title for new manga: {Title}", mangaTitle);

            // Determine category from folder path
            Category? category = await ResolveCategoryForPathAsync(filePath, scanRootPath);

            Manga newManga;
            string? metadataPath = null;
            try
            {
                (newManga, metadataPath) = await CreateNewMangaEntityWithContextAsync(filePath, fileHash, mangaTitle);
            }
            catch (Exception ex) when (ex is InvalidOperationException or SharpCompress.Common.ArchiveException or IOException)
            {
                _logger.LogWarning(ex, "Falling back to legacy extraction for file: {FilePath}", filePath);
                (newManga, metadataPath) = await CreateNewMangaEntityLegacyAsync(filePath, fileHash, mangaTitle);
            }

            // Assign category
            if (category != null)
            {
                newManga.CategoryId = category.CategoryId;
            }

            // Optimization: If we have a reusable thumbnail from a duplicate file, use it
            if (!string.IsNullOrEmpty(reusedThumbnailPath) && File.Exists(reusedThumbnailPath))
            {
                _logger.LogDebug("Reusing existing thumbnail for new duplicate entry: {ThumbnailPath}", reusedThumbnailPath);
                newManga.ThumbnailPath = reusedThumbnailPath;
            }

            return (newManga, metadataPath);
        }

        /// <summary>
        /// Resolves the category for a given file path based on the directory structure.
        /// </summary>
        private async Task<Category?> ResolveCategoryForPathAsync(string filePath, string? scanRootPath)
        {
            try
            {
                var directory = Path.GetDirectoryName(filePath);
                if (string.IsNullOrEmpty(directory)) return null;

                List<string> segments;

                if (!string.IsNullOrEmpty(scanRootPath))
                {
                    // Efficient and correct relative path calculation using configured root
                    var relativePath = Path.GetRelativePath(scanRootPath, directory);

                    _logger.LogDebug("[CategoryDebug] Resolving category for '{Directory}'. ScanRoot: '{ScanRoot}', Relative: '{Relative}'",
                        directory, scanRootPath, relativePath);

                    if (relativePath == "." || string.IsNullOrEmpty(relativePath))
                    {
                        segments = [];
                    }
                    else
                    {
                        segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                            .Where(s => !string.IsNullOrWhiteSpace(s))
                                            .ToList();
                    }
                }
                else
                {
                    // Fallback legacy heuristic (less accurate)
                    segments = directory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                            .Where(s => !string.IsNullOrWhiteSpace(s))
                                            .ToList();

                    // Try to clean up path by taking only known good segments if we can guess
                    var interestingSegments = new List<string>();
                    if (segments.Count > 0) interestingSegments.Add(segments[segments.Count - 1]);
                    if (segments.Count >= 2)
                    {
                        var grandparent = segments[segments.Count - 2];
                        if (!grandparent.Contains(':') && grandparent.Length > 1)
                        {
                            interestingSegments.Insert(0, grandparent);
                        }
                    }
                    segments = interestingSegments;
                }

                if (segments.Count > 0)
                {
                    return await _mangaRepository.GetOrCreateCategoryPathAsync(segments);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error determining category for file: {FilePath}", filePath);
            }

            return null;
        }

        /// <summary>
        /// Creates a new manga entity using optimized ArchiveService analysis
        /// </summary>
        private async Task<(Manga Manga, string? MetadataPath)> CreateNewMangaEntityWithContextAsync(string filePath, string fileHash, string mangaTitle)
        {
            // Use optimized AnalyzeArchiveAsync to get page count and metadata status in one pass
            // This avoids creating the heavier ArchiveContext object just for ingestion
            var (pageCount, metadataPath) = await _archiveService.AnalyzeArchiveAsync(filePath);

            var newManga = new Manga
            {
                FilePath = filePath,
                FileHash = fileHash,
                Title = mangaTitle,
                FileSize = new FileInfo(filePath).Length,
                LastModified = new FileInfo(filePath).LastWriteTimeUtc,
                DateAdded = DateTime.UtcNow,
                DateUpdated = DateTime.UtcNow,
                CreatedAt = DateTimeOffset.UtcNow,
                TotalPages = pageCount,
                MangaTags = [],
                MangaAuthors = [],
                MangaArtists = [],
                MangaEvents = [],
                MangaGroups = [],
                MangaSeries = [],
                MangaMagazines = [],
                MangaPages = []
            };

            _logger.LogDebug("Created new manga with title: '{Title}', {PageCount} pages (using AnalyzeArchiveAsync)", newManga.Title, newManga.TotalPages);

            // Check if metadata exists 
            if (!string.IsNullOrEmpty(metadataPath))
            {
                _logger.LogDebug("Metadata found in archive, marking for deferred extraction: {FilePath}", filePath);
            }
            else
            {
                _logger.LogDebug("No metadata file found in archive: {FilePath}", filePath);
            }

            // Thumbnail logic is handled via queue consumer (deferred)
            _logger.LogDebug("Thumbnail generation will be handled asynchronously for: {FilePath}", filePath);

            return (newManga, metadataPath);
        }

        /// <summary>
        /// Creates a new manga entity using legacy method (opens archive multiple times)
        /// Used as fallback when ArchiveContext fails (e.g., in unit tests with mock files)
        /// </summary>
        private Task<(Manga Manga, string? MetadataPath)> CreateNewMangaEntityLegacyAsync(string filePath, string fileHash, string mangaTitle)
        {
            var newManga = new Manga
            {
                FilePath = filePath,
                FileHash = fileHash,
                Title = mangaTitle,
                FileSize = new FileInfo(filePath).Length,
                LastModified = new FileInfo(filePath).LastWriteTimeUtc,
                DateAdded = DateTime.UtcNow,
                DateUpdated = DateTime.UtcNow,
                CreatedAt = DateTimeOffset.UtcNow,
                TotalPages = _archiveService.GetTotalPages(filePath),
                MangaTags = [],
                MangaAuthors = [],
                MangaArtists = [],
                MangaEvents = [],
                MangaGroups = [],
                MangaSeries = [],
                MangaMagazines = [],
                MangaPages = []
            };

            _logger.LogDebug("Created new manga with title: '{Title}' (using legacy method)", newManga.Title);

            // Check for metadata file (deferred extraction)
            string? metadataPath = null;
            try
            {
                metadataPath = _archiveService.FindMetadataFile(filePath);

                if (!string.IsNullOrEmpty(metadataPath))
                    _logger.LogDebug("Metadata found in archive (legacy), marking for deferred extraction: {FilePath}", filePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to check metadata presence in legacy mode: {FilePath}", filePath);
            }

            // Create thumbnail
            _logger.LogDebug("Thumbnail generation will be handled asynchronously for: {FilePath}", filePath);
            // Logic moved to ProcessMangaThumbnailConsumer

            return Task.FromResult((newManga, metadataPath));
        }






        /// <summary>
        /// Adds a manga entity to the database
        /// </summary>
        /// <param name="manga">The manga entity to add</param>
        /// <param name="filePath">The path to the manga file</param>
        /// <returns>The added manga entity or null if the addition failed</returns>
        private async Task<Manga?> AddMangaToDatabaseAsync(Manga manga, string filePath)
        {
            try
            {
                _logger.LogDebug("Before CreateAsync call for manga: {Title}, FilePath: {FilePath}, Tags: {TagCount}, Series: {SeriesCount}, Groups: {GroupCount}, Artists: {ArtistCount}",
                    manga.Title,
                    manga.FilePath,
                    manga.MangaTags?.Count ?? 0,
                    manga.MangaSeries?.Count ?? 0,
                    manga.MangaGroups?.Count ?? 0,
                    manga.MangaArtists?.Count ?? 0);

                // Dump the parsed filename results
                // var parsedData = _fileProcessingService.ParseFilename(filePath);
                // _logger.LogDebug("ParseFilename results - Title: {Title}, Circle: {Circle}, Series: {Series}, Tags: {Tags}", 
                //     parsedData.Item2, parsedData.Item3, parsedData.Item4, string.Join(", ", parsedData.Item1 ?? new List<string>()));

                var createdManga = await _mangaRepository.CreateAsync(manga);
                _logger.LogDebug("After CreateAsync call, result: {Result}", createdManga != null ? "Not Null" : "Null");

                if (createdManga != null)
                {
                    _logger.LogInformation("Added new manga (ID: {MangaId}): {Title} ({FilePath})",
                        createdManga.MangaId, createdManga.Title, filePath);

                    // Update category's LastModified when new manga is added
                    if (createdManga.CategoryId.HasValue)
                    {
                        await _mangaRepository.UpdateCategoryLastModifiedAsync(createdManga.CategoryId.Value);
                    }

                    return createdManga;
                }
                else
                {
                    _logger.LogWarning("CreateAsync returned null for manga: {Title}, FilePath: {FilePath}", manga.Title, manga.FilePath);
                    return manga; // Return the original manga if repository returns null
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding manga to database: {FilePath}", filePath);
                return null;
            }
        }
    }
}
