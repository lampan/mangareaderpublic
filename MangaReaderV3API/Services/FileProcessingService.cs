using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using SharpCompress.Archives;
using SkiaSharp;

namespace MangaReaderAPI.Services
{
    public class FileProcessingService : IFileProcessingService
    {
        // Compiled once; used in ExtractPageNumber which is called per archive entry.
        private static readonly System.Text.RegularExpressions.Regex PageNumberRegex =
            new(@"(\d+)", System.Text.RegularExpressions.RegexOptions.Compiled);

        private readonly ILogger<FileProcessingService> _logger;
        private readonly string _baseDirectory;
        private readonly string _thumbnailDirectory;
        private readonly IFileProcessingHelper _fileProcessingHelper;
        private readonly ISystemConfigService? _configService;

        public FileProcessingService(ILogger<FileProcessingService> logger, IConfiguration configuration, IFileProcessingHelper fileProcessingHelper, ISystemConfigService? configService = null)
        {
            _logger = logger;
            _baseDirectory = configuration.GetValue<string>("FileProcessingService:MangaFolderDirectory") ?? throw new InvalidOperationException("MangaFolderDirectory configuration is missing");
            _thumbnailDirectory = configuration.GetValue<string>("FileProcessingService:ThumbnailDirectory") ?? throw new InvalidOperationException("ThumbnailDirectory configuration is missing");
            _fileProcessingHelper = fileProcessingHelper;
            _configService = configService;

            // Ensure the base directory exists
            Directory.CreateDirectory(_baseDirectory);
            Directory.CreateDirectory(_thumbnailDirectory);
        }

        public async Task<string> GenerateFileHashAsync(string filePath)
        {
            try
            {
                _logger.LogDebug("Generating file hash for: {FilePath}", filePath);
                filePath = _fileProcessingHelper.NormalizePath(filePath);
                _logger.LogDebug("Normalized path: {NormalizedPath}", filePath);

                if (!File.Exists(filePath))
                {
                    _logger.LogWarning("File not found when generating hash: {FilePath}", filePath);
                    return string.Empty;
                }

                var fileInfo = new FileInfo(filePath);
                _logger.LogDebug("File size: {FileSize} bytes", fileInfo.Length);

                const long fullHashThresholdBytes = 100L * 1024 * 1024; // 100MB
                const int sampleSizeBytes = 1024 * 1024; // 1MB

                // Small files: full-file hash for stronger uniqueness.
                if (fileInfo.Length < fullHashThresholdBytes)
                {
                    await using var fullStream = new FileStream(
                        filePath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        bufferSize: 262144,
                        useAsync: true);

#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
                    var fullHashBytes = await MD5.HashDataAsync(fullStream);
#pragma warning restore CA5351
                    var fullHash = Convert.ToHexStringLower(fullHashBytes);
                    _logger.LogDebug("Generated full MD5 hash: {Hash} for file: {FilePath}", fullHash, filePath);
                    return fullHash;
                }

                // Large files: fast sampled hash (first/quarter/middle/three-quarter/last + file size).
                await using var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 262144,
                    useAsync: true);

#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
                using var md5 = MD5.Create();
#pragma warning restore CA5351
                var buffer = new byte[sampleSizeBytes];

                var offsets = new[]
                {
                    0L,
                    Math.Max(0L, (fileInfo.Length / 4) - (sampleSizeBytes / 2)),
                    Math.Max(0L, (fileInfo.Length / 2) - (sampleSizeBytes / 2)),
                    Math.Max(0L, ((fileInfo.Length * 3) / 4) - (sampleSizeBytes / 2)),
                    Math.Max(0L, fileInfo.Length - sampleSizeBytes)
                }.Distinct().OrderBy(x => x);

                foreach (var offset in offsets)
                {
                    stream.Seek(offset, SeekOrigin.Begin);
                    var bytesRead = await stream.ReadAsync(buffer.AsMemory(0, sampleSizeBytes));
                    if (bytesRead > 0)
                    {
                        md5.TransformBlock(buffer, 0, bytesRead, null, 0);
                    }
                }

                var sizeBytes = BitConverter.GetBytes(fileInfo.Length);
                md5.TransformBlock(sizeBytes, 0, sizeBytes.Length, null, 0);
                md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);

                var sampledHash = Convert.ToHexStringLower(md5.Hash!);
                _logger.LogDebug("Generated sampled MD5 hash: {Hash} for large file: {FilePath}", sampledHash, filePath);
                return sampledHash;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating file hash for: {FilePath}", filePath);
                throw;
            }
        }

        public async Task<MangaPage?> CreateMangaThumbnailAsync(Manga? mangaEntity)
        {
            if (mangaEntity == null || string.IsNullOrEmpty(mangaEntity.FilePath))
            {
                _logger.LogWarning("Manga entity or FilePath is null or empty, cannot create thumbnail.");
                return null;
            }

            try
            {

                // Check if thumbnail already exists (using FileHash for content-based paths)
                var existingThumbnailPath = GetThumbnailPath(mangaEntity.FileHash, mangaEntity.MangaId, 0);
                if (File.Exists(existingThumbnailPath))
                {
                    _logger.LogDebug("Thumbnail already exists at {ExistingThumbnailPath}", existingThumbnailPath);
                    return new MangaPage
                    {
                        MangaId = mangaEntity.MangaId,
                        PageNumber = 0,
                        ThumbnailImagePath = existingThumbnailPath
                    };
                }

                IArchive archive;
                try
                {
                    archive = ArchiveFactory.Open(mangaEntity.FilePath);
                }
                catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                {
                    _logger.LogWarning("File not found during thumbnail generation: {FilePath}", mangaEntity.FilePath);
                    return null;
                }
                using (archive)
                {
                    var entry = archive.Entries
                        .FirstOrDefault(e => !e.IsDirectory && IsSupportedImageFormat(e.Key));

                    if (entry == null)
                    {
                        _logger.LogWarning("No valid image entries found in archive: {FilePath}", mangaEntity.FilePath);
                        return null;
                    }

                    if (mangaEntity.TotalPages == 0)
                    {
                        mangaEntity.TotalPages = archive.Entries.Count(e => !e.IsDirectory && IsSupportedImageFormat(e.Key));
                    }

                    _logger.LogInformation("Creating thumbnail for MangaID: {MangaId}, FilePath: {FilePath}, Target: {ThumbnailPath}",
                        mangaEntity.MangaId, mangaEntity.FilePath, existingThumbnailPath);

                    var thumbnailData = await ProcessThumbnailAsync(entry);
                    await SaveThumbnailAsync(thumbnailData, existingThumbnailPath);

                    _logger.LogInformation("Saved thumbnail for MangaID: {MangaId}, Path: {ThumbnailPath}, Size: {Size} bytes",
                        mangaEntity.MangaId, existingThumbnailPath, thumbnailData.Length);

                    return new MangaPage
                    {
                        MangaId = mangaEntity.MangaId,
                        ThumbnailImagePath = existingThumbnailPath,
                        PageNumber = 0
                    };
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating thumbnail for manga: {Title} ({FilePath})",
                    mangaEntity.Title, mangaEntity.FilePath);
                return null;
            }
        }

        private static IArchiveEntry? FindFirstImageEntry(IArchive archive)
        {
            var validImageExtensions = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif" };

            foreach (var entry in archive.Entries)
            {
                if (!entry.IsDirectory &&
                    entry.Key != null &&
                    validImageExtensions.Any(ext => ext.Equals(Path.GetExtension(entry.Key), StringComparison.OrdinalIgnoreCase)))
                {
                    return entry;
                }

                if (entry.IsDirectory && entry.Key != null)
                {
                    foreach (var nestedEntry in archive.Entries.Where(e =>
                        e.Key != null &&
                        entry.Key != null &&
                        e.Key.StartsWith(entry.Key) &&
                        !e.Key.Equals(entry.Key)))
                    {
                        if (nestedEntry.Key != null &&
                            validImageExtensions.Any(ext => ext.Equals(Path.GetExtension(nestedEntry.Key), StringComparison.OrdinalIgnoreCase)))
                        {
                            return nestedEntry;
                        }
                    }
                }
            }
            return null;
        }

        private async Task<byte[]> ProcessThumbnailAsync(IArchiveEntry entry)
        {
            try
            {
                using var memoryStream = new MemoryStream();
                await entry.OpenEntryStream().CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                if (memoryStream.Length == 0)
                {
                    _logger.LogWarning("Empty stream for entry: {EntryKey}", entry.Key);
                    throw new InvalidOperationException("Empty stream for entry");
                }

                // OPTIMIZATION: Use SKCodec to decode. 
                using var codec = SKCodec.Create(memoryStream);
                if (codec == null)
                {
                    _logger.LogWarning("Failed to create codec for entry: {EntryKey}", entry.Key);
                    // Fallback to direct decoding if codec creation fails (rare but possible for some formats)
                    memoryStream.Position = 0;
                    using var fallbackBitmap = SKBitmap.Decode(memoryStream);
                    if (fallbackBitmap == null)
                    {
                        throw new InvalidOperationException("Failed to decode image with both Codec and direct Decode");
                    }
                    return EncodeBitmap(fallbackBitmap);
                }

                // Create a bitmap with the codec's information
                var info = codec.Info;
                using var skBitmap = new SKBitmap(info);

                // Decode the pixels (get the first frame)
                var result = codec.GetPixels(info, skBitmap.GetPixels());

                if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
                {
                    _logger.LogWarning("Failed to get pixels for entry: {EntryKey}, Result: {Result}", entry.Key, result);
                    // Try direct decode as last resort
                    memoryStream.Position = 0;
                    using var fallbackBitmap = SKBitmap.Decode(memoryStream);
                    if (fallbackBitmap == null)
                    {
                        throw new InvalidOperationException($"Failed to decode image: {result}");
                    }
                    return EncodeBitmap(fallbackBitmap);
                }

                return EncodeBitmap(skBitmap);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing thumbnail for entry: {EntryKey}", entry.Key);
                throw;
            }
        }

        private byte[] EncodeBitmap(SKBitmap sourceBitmap)
        {
            var resizeInfo = CalculateResizeInfo(sourceBitmap.Width, sourceBitmap.Height);

            // Use Medium quality for better performance/quality balance
            using var resizedBitmap = sourceBitmap.Resize(resizeInfo, new SKSamplingOptions(SKFilterMode.Linear));

            if (resizedBitmap == null)
            {
                // Fallback if resize fails (shouldn't happen usually)
                using var image = SKImage.FromBitmap(sourceBitmap);
                using var data = image.Encode(SKEncodedImageFormat.Webp, 80);
                return data.ToArray();
            }

            using var resizedImage = SKImage.FromBitmap(resizedBitmap);
            // Encode to WebP at 80 quality
            using var resizedData = resizedImage.Encode(SKEncodedImageFormat.Webp, 80);
            return resizedData.ToArray();
        }

        private SKImageInfo CalculateResizeInfo(int width, int height)
        {
            int maxDimension = _configService?.GetValue("FileProcessing.ThumbnailMaxDimension", 600) ?? 600;
            double scale = Math.Min((double)maxDimension / width, (double)maxDimension / height);

            // Ensure we're not upscaling small images
            if (scale > 1.0) scale = 1.0;

            // Round dimensions to even numbers for better memory alignment
            int newWidth = (int)(width * scale);
            int newHeight = (int)(height * scale);

            // Ensure dimensions are even numbers (better for some codecs)
            newWidth += newWidth % 2;
            newHeight += newHeight % 2;

            // Use the default color type instead of specifying one
            return new SKImageInfo(newWidth, newHeight);
        }

        private static async Task SaveThumbnailAsync(byte[] thumbnailData, string thumbnailPath)
        {
            var directoryName = Path.GetDirectoryName(thumbnailPath);
            if (!string.IsNullOrEmpty(directoryName))
            {
                Directory.CreateDirectory(directoryName);
            }

            var tempPath = $"{thumbnailPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var fileStream = new FileStream(
                    tempPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 4096,
                    FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await fileStream.WriteAsync(thumbnailData);
                }

                File.Move(tempPath, thumbnailPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
                throw;
            }
        }

        private async Task<(byte[] thumbnailData, string thumbnailPath)> ProcessAndSaveThumbnailAsync(IArchiveEntry entry, string filePath, int pageNumber)
        {
            try
            {
                await using var imageStream = entry.OpenEntryStream();
                using var skBitmap = SKBitmap.Decode(imageStream);
                // Use the same configurable max-dimension as the primary thumbnail path.
                using var resizedBitmap = skBitmap.Resize(CalculateResizeInfo(skBitmap.Width, skBitmap.Height), new SKSamplingOptions(SKFilterMode.Linear));

                // Encode the bitmap as a WebP image
                using var image = SKImage.FromBitmap(resizedBitmap);
                using var data = image.Encode(SKEncodedImageFormat.Webp, 85);
                byte[] thumbnailData = data.ToArray();

                // Normalize and prepare the file path
                filePath = _fileProcessingHelper.NormalizePath(filePath);
                string hash = GenerateHash(filePath, pageNumber);
                string thumbnailPath = GetThumbnailStoragePath(hash, _thumbnailDirectory);
                thumbnailPath = Path.ChangeExtension(thumbnailPath, ".webp");

                // Ensure the directory exists
                string? directoryName = Path.GetDirectoryName(thumbnailPath);
                if (!string.IsNullOrEmpty(directoryName))
                {
                    Directory.CreateDirectory(directoryName);
                }

                // Save the thumbnail data to the specified path
                await File.WriteAllBytesAsync(thumbnailPath, thumbnailData);

                return (thumbnailData, thumbnailPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing thumbnail for page {PageNumber} of file: {FilePath}", pageNumber, filePath);
                return (Array.Empty<byte>(), string.Empty);
            }
        }

        public async Task<List<MangaPage>> CreateAllMangaThumbnailsAsync(Manga? mangaEntity)
        {
            if (mangaEntity == null || string.IsNullOrEmpty(mangaEntity.FilePath))
            {
                _logger.LogWarning("Cannot create thumbnails for null manga entity");
                return [];
            }

            try
            {

                mangaEntity.FilePath = _fileProcessingHelper.NormalizePath(mangaEntity.FilePath);

                using var archive = ArchiveFactory.Open(mangaEntity.FilePath);

                // Count the total number of pages (entries)
                mangaEntity.TotalPages = archive.Entries.Count(e => !e.IsDirectory && IsSupportedImageFormat(e.Key));

                List<MangaPage> mangaPages = [];
                int pageNumber = 0;
                foreach (var entry in archive.Entries)
                {
                    if (!entry.IsDirectory && IsSupportedImageFormat(entry.Key)
                        && entry.Key != null && !entry.Key.Contains(".."))
                    {
                        var (thumbnailData, thumbnailPath) = await ProcessAndSaveThumbnailAsync(entry, mangaEntity.FilePath, pageNumber);

                        if (!string.IsNullOrEmpty(thumbnailPath))
                        {
                            var mangaPage = new MangaPage
                            {
                                MangaId = mangaEntity.MangaId,
                                ThumbnailImagePath = thumbnailPath,
                                PageNumber = pageNumber
                            };

                            mangaPages.Add(mangaPage);
                        }

                        pageNumber++;
                    }
                }

                return mangaPages;
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("is not a valid zip file") || ex.Message.Contains("Could not find Central Directory Header"))
            {
                _logger.LogError(ex, "Invalid archive format for file {FilePath}: {Message}", mangaEntity.FilePath, ex.Message);
                return [];
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating all thumbnails for manga {MangaId}: {Message}", mangaEntity.MangaId, ex.Message);
                return [];
            }
        }

        /// <summary>
        /// Gets the thumbnail path based on file hash (content identifier) for uniqueness.
        /// Using file hash ensures each unique file content has its own thumbnail.
        /// </summary>
        private string GetThumbnailPath(string? fileHash, int mangaId, int pageNumber)
        {
            if (string.IsNullOrEmpty(fileHash))
            {
                // If no file hash, fall back to using mangaId to ensure uniqueness
                _logger.LogWarning("FileHash is null or empty for MangaId {MangaId}, using MangaId as fallback", mangaId);
                var fallbackHash = GenerateHash($"manga_{mangaId}", pageNumber);
                return GetThumbnailStoragePath(fallbackHash, _thumbnailDirectory);
            }

            var hash = GenerateHash(fileHash, pageNumber);
            var thumbnailPath = GetThumbnailStoragePath(hash, _thumbnailDirectory);
            return thumbnailPath;
        }

        private static bool IsSupportedImageFormat(string? filename)
        {
            if (string.IsNullOrEmpty(filename))
                return false;

            // SkiaSharp natively decodes all of these. GIF thumbnails use the first frame.
            var supportedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };
            var extension = Path.GetExtension(filename).ToLowerInvariant();
            return supportedExtensions.Contains(extension);
        }

        /// <summary>
        /// Generates a hash for thumbnail path based on content identifier (fileHash) and page number.
        /// This ensures unique thumbnails per file content, not just file path.
        /// </summary>
        private static string GenerateHash(string? contentIdentifier, int? pageNumber)
        {
            if (string.IsNullOrEmpty(contentIdentifier))
            {
                return Guid.NewGuid().ToString("N");
            }

            // Combine content identifier (file hash) with page number for unique thumbnail per page
            var input = $"{contentIdentifier}_{pageNumber}";
            var bytes = System.Text.Encoding.UTF8.GetBytes(input);
            // MD5 is used here for generating thumbnail path hashes, not cryptographic security
#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
            var hashBytes = MD5.HashData(bytes);
#pragma warning restore CA5351
            var hash = Convert.ToHexStringLower(hashBytes);

            return hash;
        }

        private string GetThumbnailStoragePath(string hash, string baseFolder)
        {
            string hashPath = GenerateHashedPath(hash, baseFolder);
            string filename = hash + ".webp";
            return Path.Combine(hashPath, filename);
        }

        private string GenerateHashedPath(string hash, string baseFolder)
        {
            baseFolder = _fileProcessingHelper.NormalizePath(baseFolder);

            string subdir1 = hash[..2];
            string subdir2 = hash.Substring(2, 2);

            string dirPath = Path.Combine(baseFolder, subdir1, subdir2);

            Directory.CreateDirectory(dirPath);

            return dirPath;
        }

        private static int ExtractPageNumber(string filename, int defaultPageNumber = -1)
        {
            var match = PageNumberRegex.Match(filename);
            if (!match.Success) return defaultPageNumber;
            return int.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var page)
                ? page
                : defaultPageNumber;
        }

        public async Task<string> SaveFileAsync(IFormFile file)
        {
            try
            {
                var safeName = Path.GetFileName(file.FileName);
                var path = _fileProcessingHelper.NormalizePath(Path.Combine(_baseDirectory, safeName));

                // Validate the resolved path is within the base directory
                var fullPath = Path.GetFullPath(path);
                var fullBase = Path.GetFullPath(_baseDirectory + Path.DirectorySeparatorChar);
                if (!fullPath.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("File path escapes base directory");

                await using var stream = new FileStream(fullPath, FileMode.Create);
                await file.CopyToAsync(stream);

                return fullPath;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving file: {FileName}", file.FileName);
                throw;
            }
        }

        /// <summary>
        /// Alias for GenerateFileHashAsync to match interface
        /// </summary>
        public Task<string> CalculateFileHashAsync(string filePath)
        {
            _logger.LogDebug("CalculateFileHashAsync called for: {FilePath}", filePath);
            return GenerateFileHashAsync(filePath);
        }

        /// <summary>
        /// Creates a thumbnail for a manga file
        /// </summary>
        public async Task<MangaPage?> CreateThumbnailAsync(string? filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                _logger.LogWarning("File path is null or empty, cannot create thumbnail.");
                return null;
            }

            try
            {
                filePath = _fileProcessingHelper.NormalizePath(filePath);

                if (!File.Exists(filePath))
                {
                    _logger.LogWarning("File not found: {FilePath}", filePath);
                    return null;
                }

                var hash = GenerateHash(filePath, 0);
                var thumbnailPath = GetThumbnailStoragePath(hash, _thumbnailDirectory);

                if (File.Exists(thumbnailPath))
                {
                    _logger.LogDebug("Thumbnail already exists at {ThumbnailPath}", thumbnailPath);
                    return new MangaPage
                    {
                        MangaId = 0, // No associated manga ID when called directly with filePath
                        PageNumber = 0,
                        ThumbnailImagePath = thumbnailPath
                    };
                }

                using var archive = ArchiveFactory.Open(filePath);
                var coverEntry = FindFirstImageEntry(archive);
                if (coverEntry == null)
                {
                    _logger.LogWarning("No image entries found in archive: {FilePath}", filePath);
                    return null;
                }

                try
                {
                    var thumbnailData = await ProcessThumbnailAsync(coverEntry);
                    await SaveThumbnailAsync(thumbnailData, thumbnailPath);

                    return new MangaPage
                    {
                        MangaId = 0, // No associated manga ID when called directly with filePath
                        PageNumber = 0,
                        ThumbnailImagePath = thumbnailPath
                    };
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing thumbnail for file: {FilePath}", filePath);
                    // Return a valid MangaPage with empty thumbnail path
                    return new MangaPage
                    {
                        ThumbnailImagePath = null, // Empty thumbnail path for corrupted images
                        PageNumber = 0
                    };
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating thumbnail for file: {FilePath}", filePath);
                return null;
            }
        }

        /// <summary>
        /// Creates a thumbnail from an already-open archive context (more efficient - avoids reopening archive)
        /// </summary>
        /// <param name="archiveContext">The open archive context</param>
        /// <returns>A MangaPage object containing the thumbnail information</returns>
        public async Task<MangaPage?> CreateThumbnailFromContextAsync(ArchiveContext archiveContext)
        {
            if (archiveContext == null)
            {
                _logger.LogWarning("ArchiveContext is null, cannot create thumbnail.");
                return null;
            }

            try
            {
                var filePath = _fileProcessingHelper.NormalizePath(archiveContext.FilePath);

                var hash = GenerateHash(filePath, 0);
                var thumbnailPath = GetThumbnailStoragePath(hash, _thumbnailDirectory);

                if (File.Exists(thumbnailPath))
                {
                    _logger.LogDebug("Thumbnail already exists at {ThumbnailPath}", thumbnailPath);
                    return new MangaPage
                    {
                        MangaId = 0,
                        PageNumber = 0,
                        ThumbnailImagePath = thumbnailPath
                    };
                }

                var firstImage = archiveContext.FirstImageEntry;
                if (firstImage == null)
                {
                    _logger.LogWarning("No image entries found in archive: {FilePath}", filePath);
                    return null;
                }

                try
                {
                    // Use the context's stream instead of opening the archive again
                    using var imageStream = archiveContext.OpenEntryStream(firstImage);
                    var thumbnailData = await ProcessThumbnailFromStreamAsync(imageStream, firstImage.Key);
                    await SaveThumbnailAsync(thumbnailData, thumbnailPath);

                    return new MangaPage
                    {
                        MangaId = 0,
                        PageNumber = 0,
                        ThumbnailImagePath = thumbnailPath
                    };
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing thumbnail from context for file: {FilePath}", filePath);
                    return new MangaPage
                    {
                        ThumbnailImagePath = null,
                        PageNumber = 0
                    };
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating thumbnail from context for file: {FilePath}", archiveContext.FilePath);
                return null;
            }
        }

        /// <summary>
        /// Processes a thumbnail from a stream (used by CreateThumbnailFromContextAsync)
        /// </summary>
        private async Task<byte[]> ProcessThumbnailFromStreamAsync(Stream imageStream, string? entryKey)
        {
            try
            {
                using var memoryStream = new MemoryStream();
                await imageStream.CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                if (memoryStream.Length == 0)
                {
                    _logger.LogWarning("Empty stream for entry: {EntryKey}", entryKey);
                    throw new InvalidOperationException("Empty stream for entry");
                }

                using var skBitmap = SKBitmap.Decode(memoryStream);
                if (skBitmap == null)
                {
                    _logger.LogWarning("Failed to decode image for entry: {EntryKey}", entryKey);
                    throw new InvalidOperationException("Failed to decode image");
                }

                var resizeInfo = CalculateResizeInfo(skBitmap.Width, skBitmap.Height);
                using var resizedBitmap = skBitmap.Resize(resizeInfo, new SKSamplingOptions(SKFilterMode.Linear));
                using var image = SKImage.FromBitmap(resizedBitmap);
                using var data = image.Encode(SKEncodedImageFormat.Webp, 85);
                return data.ToArray();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing thumbnail from stream for entry: {EntryKey}", entryKey);
                throw;
            }
        }
    }
}
