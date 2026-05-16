using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using MangaReaderAPI.Enums;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using SharpCompress.Archives;

namespace MangaReaderAPI.Services
{
    /// <summary>
    /// Service for handling archive files
    /// </summary>
    public class ArchiveService : IArchiveService
    {
        private readonly ILogger<ArchiveService> _logger;
        private readonly RecyclableMemoryStreamManager? _recyclableMemoryStreamManager;

        public ArchiveService(ILogger<ArchiveService> logger, RecyclableMemoryStreamManager? recyclableMemoryStreamManager = null)
        {
            _logger = logger;
            _recyclableMemoryStreamManager = recyclableMemoryStreamManager;
        }

        /// <summary>
        /// Validates archive format by checking magic bytes against file extension.
        /// ZIP: 0x504B, RAR: 0x526172
        /// </summary>
        private bool ValidateArchiveMagicBytes(string filePath, FileExtensionType extensionType)
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Length < 4) return false;

                Span<byte> header = stackalloc byte[7];
                var bytesRead = fs.Read(header);
                if (bytesRead < 2) return false;

                bool isZipMagic = header[0] == 0x50 && header[1] == 0x4B;
                bool isRarMagic = bytesRead >= 7 && header[0] == 0x52 && header[1] == 0x61 && header[2] == 0x72 && header[3] == 0x21 && header[4] == 0x1A && header[5] == 0x07;

                return extensionType switch
                {
                    FileExtensionType.Zip or FileExtensionType.Cbz => isZipMagic,
                    FileExtensionType.Rar or FileExtensionType.Cbr => isRarMagic,
                    _ => true // Unknown format, skip validation
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to validate magic bytes for {FilePath}", filePath);
                return true; // Allow processing on validation failure
            }
        }

        /// <summary>
        /// Gets the total number of pages in an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>The number of pages</returns>
        public int GetTotalPages(string filePath)
        {
            try
            {
                var extensionType = FileExtensionHelper.GetFileExtensionType(filePath);
                _logger.LogDebug("Counting pages in file: {FilePath} with extension type {ExtensionType}", filePath, extensionType);

                if (!ValidateArchiveMagicBytes(filePath, extensionType))
                {
                    _logger.LogWarning("Archive magic bytes mismatch for {FilePath} (extension: {ExtensionType}). File may be corrupt or mislabeled.", filePath, extensionType);
                    return 0;
                }

                return extensionType switch
                {
                    FileExtensionType.Zip or FileExtensionType.Cbz => GetZipArchiveImageCount(filePath),
                    FileExtensionType.Rar or FileExtensionType.Cbr => GetRarArchiveImageCount(filePath),
                    _ => 0
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error counting pages in file: {FilePath}", filePath);
                return 0;
            }
        }

        /// <summary>
        /// Gets a list of all entries in an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>A list of entry paths</returns>
        public List<string> GetEntries(string filePath)
        {
            try
            {
                var extensionType = FileExtensionHelper.GetFileExtensionType(filePath);
                _logger.LogDebug("Getting entries from file: {FilePath} with extension type {ExtensionType}", filePath, extensionType);

                return extensionType switch
                {
                    FileExtensionType.Zip or FileExtensionType.Cbz => GetZipArchiveEntries(filePath),
                    FileExtensionType.Rar or FileExtensionType.Cbr => GetRarArchiveEntries(filePath),
                    _ => []
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting entries from file: {FilePath}", filePath);
                return [];
            }
        }

        /// <summary>
        /// Gets a list of all image entries in an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>A list of image entry paths</returns>
        public List<string> GetImageEntries(string filePath)
        {
            try
            {
                var entries = GetEntries(filePath);
                return [.. entries.Where(e => FileExtensionHelper.IsImageFile(e))];
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting image entries from file: {FilePath}", filePath);
                return [];
            }
        }

        /// <summary>
        /// Extracts a specific entry from an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <param name="entryPath">The path of the entry to extract</param>
        /// <returns>A stream containing the extracted entry</returns>
        public async Task<Stream> ExtractEntryAsync(string filePath, string entryPath)
        {
            try
            {
                var extensionType = FileExtensionHelper.GetFileExtensionType(filePath);
                _logger.LogDebug("Extracting entry {EntryPath} from file: {FilePath} with extension type {ExtensionType}",
                    entryPath, filePath, extensionType);

                return extensionType switch
                {
                    FileExtensionType.Zip or FileExtensionType.Cbz => await ExtractZipEntryAsync(filePath, entryPath),
                    FileExtensionType.Rar or FileExtensionType.Cbr => await ExtractRarEntryAsync(filePath, entryPath),
                    _ => throw new NotSupportedException($"Unsupported archive format: {extensionType}")
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting entry {EntryPath} from file: {FilePath}", entryPath, filePath);
                throw;
            }
        }

        /// <summary>
        /// Extracts a specific entry from an archive file to a destination path
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <param name="entryPath">The path of the entry to extract</param>
        /// <param name="destinationPath">The path to extract the entry to</param>
        /// <returns>True if the extraction was successful</returns>
        public async Task<bool> ExtractEntryToFileAsync(string filePath, string entryPath, string destinationPath)
        {
            try
            {
                using var entryStream = await ExtractEntryAsync(filePath, entryPath);
                using var fileStream = File.Create(destinationPath);
                await entryStream.CopyToAsync(fileStream);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting entry {EntryPath} from file {FilePath} to {DestinationPath}",
                    entryPath, filePath, destinationPath);
                return false;
            }
        }

        /// <summary>
        /// Finds a metadata file in an archive
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>The path of the metadata file, or null if not found</returns>
        public string? FindMetadataFile(string filePath)
        {
            try
            {
                var entries = GetEntries(filePath);

                // Look for metadata files in the archive
                return entries.FirstOrDefault(e =>
                    FileExtensionHelper.IsMetadataFile(e) &&
                    (e.Contains("metadata", StringComparison.OrdinalIgnoreCase) ||
                     e.Contains("info", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding metadata file in archive: {FilePath}", filePath);
                return null;
            }
        }

        /// <summary>
        /// Analyzes an archive to get page count and metadata file path in a single pass
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>A tuple containing total pages and optional metadata entry path</returns>
        public Task<(int TotalPages, string? MetadataEntryPath)> AnalyzeArchiveAsync(string filePath)
        {
            try
            {
                var extensionType = FileExtensionHelper.GetFileExtensionType(filePath);
                _logger.LogDebug("Analyzing archive: {FilePath} with extension type {ExtensionType}", filePath, extensionType);

                return extensionType switch
                {
                    FileExtensionType.Zip or FileExtensionType.Cbz => Task.FromResult(AnalyzeZipArchive(filePath)),
                    FileExtensionType.Rar or FileExtensionType.Cbr => Task.FromResult(AnalyzeRarArchive(filePath)),
                    _ => Task.FromResult((0, (string?)null))
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error analyzing archive: {FilePath}", filePath);
                return Task.FromResult((0, (string?)null));
            }
        }

        private (int TotalPages, string? MetadataEntryPath) AnalyzeZipArchive(string filePath)
        {
            try
            {
                using var archive = ZipFile.OpenRead(filePath);
                int imageCount = 0;
                string? metadataPath = null;

                foreach (var entry in archive.Entries)
                {
                    if (FileExtensionHelper.IsImageFile(entry.Name))
                    {
                        imageCount++;
                    }
                    else if (metadataPath == null &&
                             FileExtensionHelper.IsMetadataFile(entry.Name) &&
                             (entry.Name.Contains("metadata", StringComparison.OrdinalIgnoreCase) ||
                              entry.Name.Contains("info", StringComparison.OrdinalIgnoreCase)))
                    {
                        metadataPath = entry.FullName;
                    }
                }

                return (imageCount, metadataPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error analyzing ZIP archive: {FilePath}", filePath);
                return (0, null);
            }
        }

        private (int TotalPages, string? MetadataEntryPath) AnalyzeRarArchive(string filePath)
        {
            try
            {
                using var archive = SharpCompress.Archives.ArchiveFactory.Open(filePath);
                int imageCount = 0;
                string? metadataPath = null;

                foreach (var entry in archive.Entries)
                {
                    if (entry.IsDirectory) continue;

                    // SharpCompress keys can be full paths
                    if (FileExtensionHelper.IsImageFile(entry.Key ?? string.Empty))
                    {
                        imageCount++;
                    }
                    else if (metadataPath == null &&
                             FileExtensionHelper.IsMetadataFile(entry.Key ?? string.Empty) &&
                             ((entry.Key ?? "").Contains("metadata", StringComparison.OrdinalIgnoreCase) ||
                              (entry.Key ?? "").Contains("info", StringComparison.OrdinalIgnoreCase)))
                    {
                        metadataPath = entry.Key;
                    }
                }

                return (imageCount, metadataPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error analyzing RAR archive: {FilePath}", filePath);
                return (0, null);
            }
        }

        #region Private Methods

        private int GetZipArchiveImageCount(string filePath)
        {
            try
            {
                using var archive = ZipFile.OpenRead(filePath);
                _logger.LogDebug("ZIP archive opened with {EntryCount} entries", archive.Entries.Count);

                // Log all entries for debugging
                _logger.LogDebug("Listing all entries in archive:");
                foreach (var entry in archive.Entries)
                {
                    var isImage = FileExtensionHelper.IsImageFile(entry.Name);
                    var entryExtension = Path.GetExtension(entry.Name).ToLowerInvariant();
                    _logger.LogDebug("Archive entry: {EntryName}, Extension: {Extension}, IsImage: {IsImage}",
                        entry.Name, entryExtension, isImage);
                }

                List<ZipArchiveEntry> imageEntries = [.. archive.Entries
                    .Where(e => FileExtensionHelper.IsImageFile(e.Name))];

                _logger.LogDebug("Found {ImageCount} image entries in archive {FilePath}", imageEntries.Count, filePath);

                if (imageEntries.Count > 0)
                {
                    _logger.LogDebug("Image entries found:");
                    foreach (var imageEntry in imageEntries)
                    {
                        _logger.LogDebug("Image entry: {EntryName}, Extension: {Extension}",
                            imageEntry.Name, Path.GetExtension(imageEntry.Name).ToLowerInvariant());
                    }
                }
                else
                {
                    _logger.LogWarning("No image entries found in archive: {FilePath}", filePath);
                }

                return imageEntries.Count;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error opening ZIP archive: {FilePath}", filePath);
                return 0;
            }
        }

        private int GetRarArchiveImageCount(string filePath)
        {
            try
            {
                using var archive = SharpCompress.Archives.ArchiveFactory.Open(filePath);
                _logger.LogDebug("RAR archive opened with {EntryCount} entries", archive.Entries.Count());

                // Log all entries for debugging
                _logger.LogDebug("Listing all entries in archive:");
                foreach (var entry in archive.Entries)
                {
                    var isImage = FileExtensionHelper.IsImageFile(entry.Key ?? string.Empty);
                    var entryExtension = Path.GetExtension(entry.Key ?? "").ToLowerInvariant();
                    _logger.LogDebug("Archive entry: {EntryName}, Extension: {Extension}, IsImage: {IsImage}",
                        entry.Key, entryExtension, isImage);
                }

                List<IArchiveEntry> imageEntries = [.. archive.Entries
                    .Where(e => FileExtensionHelper.IsImageFile(e.Key ?? string.Empty))];

                _logger.LogDebug("Found {ImageCount} image entries in archive {FilePath}", imageEntries.Count, filePath);

                if (imageEntries.Count > 0)
                {
                    _logger.LogDebug("Image entries found:");
                    foreach (var imageEntry in imageEntries)
                    {
                        _logger.LogDebug("Image entry: {EntryName}, Extension: {Extension}",
                            imageEntry.Key ?? "unknown", Path.GetExtension(imageEntry.Key ?? "").ToLowerInvariant());
                    }
                }
                else
                {
                    _logger.LogWarning("No image entries found in archive: {FilePath}", filePath);
                }

                return imageEntries.Count;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error opening RAR archive: {FilePath}", filePath);
                return 0;
            }
        }

        private List<string> GetZipArchiveEntries(string filePath)
        {
            try
            {
                using var archive = ZipFile.OpenRead(filePath);
                return [.. archive.Entries.Select(e => e.FullName)];
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting entries from ZIP archive: {FilePath}", filePath);
                return [];
            }
        }

        private List<string> GetRarArchiveEntries(string filePath)
        {
            try
            {
                using var archive = SharpCompress.Archives.ArchiveFactory.Open(filePath);
                return [.. archive.Entries.Select(e => e.Key)];
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting entries from RAR archive: {FilePath}", filePath);
                return [];
            }
        }

        private async Task<Stream> ExtractZipEntryAsync(string filePath, string entryPath)
        {
            try
            {
                using var archive = ZipFile.OpenRead(filePath);
                var entry = archive.Entries.FirstOrDefault(e =>
                    string.Equals(e.FullName, entryPath, StringComparison.OrdinalIgnoreCase));

                if (entry == null)
                {
                    throw new FileNotFoundException($"Entry {entryPath} not found in archive {filePath}");
                }

                var memoryStream = _recyclableMemoryStreamManager?.GetStream() ?? new MemoryStream();
                using var entryStream = entry.Open();
                await entryStream.CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                return memoryStream;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting entry {EntryPath} from ZIP archive: {FilePath}", entryPath, filePath);
                throw;
            }
        }

        private async Task<Stream> ExtractRarEntryAsync(string filePath, string entryPath)
        {
            try
            {
                using var archive = SharpCompress.Archives.ArchiveFactory.Open(filePath);
                var entry = archive.Entries.FirstOrDefault(e =>
                    string.Equals(e.Key, entryPath, StringComparison.OrdinalIgnoreCase));

                if (entry == null)
                {
                    throw new FileNotFoundException($"Entry {entryPath} not found in archive {filePath}");
                }

                var memoryStream = _recyclableMemoryStreamManager?.GetStream() ?? new MemoryStream();
                using var entryStream = entry.OpenEntryStream();
                await entryStream.CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                return memoryStream;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting entry {EntryPath} from RAR archive: {FilePath}", entryPath, filePath);
                throw;
            }
        }

        #endregion
    }
}