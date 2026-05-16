using MangaReaderAPI.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using SharpCompress.Archives;

namespace MangaReaderAPI.Services
{
    /// <summary>
    /// Manages an open archive for efficient multi-operation access.
    /// Opens the archive once and provides access to all entries without reopening.
    /// </summary>
    public class ArchiveContext : IDisposable
    {
        private readonly IArchive _archive;
        private readonly string _filePath;
        private readonly ILogger? _logger;
        private readonly RecyclableMemoryStreamManager? _recyclableMemoryStreamManager;
        private readonly List<IArchiveEntry> _entries;
        private readonly List<IArchiveEntry> _imageEntries;
        private bool _disposed;

        /// <summary>
        /// The file path of the archive
        /// </summary>
        public string FilePath => _filePath;

        /// <summary>
        /// All entries in the archive
        /// </summary>
        public IReadOnlyList<IArchiveEntry> Entries => _entries;

        /// <summary>
        /// Only image entries in the archive (filtered by extension)
        /// </summary>
        public IReadOnlyList<IArchiveEntry> ImageEntries => _imageEntries;

        /// <summary>
        /// Total number of pages (images) in the archive
        /// </summary>
        public int PageCount => _imageEntries.Count;

        /// <summary>
        /// The first image entry (for thumbnail generation)
        /// </summary>
        public IArchiveEntry? FirstImageEntry => _imageEntries.FirstOrDefault();

        /// <summary>
        /// The metadata file entry (info.yaml, info.json, etc.) if found
        /// </summary>
        public IArchiveEntry? MetadataEntry { get; }

        /// <summary>
        /// The path of the metadata file within the archive
        /// </summary>
        public string? MetadataFilePath => MetadataEntry?.Key;

        /// <summary>
        /// Creates a new ArchiveContext by opening the archive once
        /// </summary>
        /// <param name="filePath">Path to the archive file</param>
        /// <param name="logger">Optional logger for debugging</param>
        /// <param name="recyclableMemoryStreamManager">Optional pooled stream manager to avoid LOH allocations</param>
        public ArchiveContext(string filePath, ILogger? logger = null, RecyclableMemoryStreamManager? recyclableMemoryStreamManager = null)
        {
            _filePath = filePath;
            _logger = logger;
            _recyclableMemoryStreamManager = recyclableMemoryStreamManager;

            _logger?.LogDebug("Opening archive context for: {FilePath}", filePath);

            _archive = ArchiveFactory.Open(filePath);

            // Cache all entries on open, rejecting path traversal entries
            _entries = _archive.Entries
                .Where(e => !e.IsDirectory)
                .Where(e => !string.IsNullOrEmpty(e.Key)
                    && !e.Key.Contains("..")
                    && !e.Key.StartsWith("/")
                    && !e.Key.StartsWith("\\"))
                .ToList();

            const int MaxEntryCount = 10_000;
            if (_entries.Count > MaxEntryCount)
            {
                _logger?.LogWarning("Archive has too many entries ({Count}), truncating to {Max}: {FilePath}",
                    _entries.Count, MaxEntryCount, filePath);
                _entries = _entries.Take(MaxEntryCount).ToList();
            }

            // Cache image entries (sorted by name for consistent page ordering)
            _imageEntries = _entries
                .Where(e => FileExtensionHelper.IsImageFile(e.Key ?? string.Empty))
                .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Find metadata file
            MetadataEntry = FindMetadataEntry();

            _logger?.LogDebug("Archive context opened: {PageCount} pages, metadata: {HasMetadata}",
                PageCount, MetadataEntry != null);
        }

        /// <summary>
        /// Finds the metadata file entry in the archive
        /// </summary>
        private IArchiveEntry? FindMetadataEntry()
        {
            var metadataFileNames = new[] { "info.yaml", "info.yml", "info.json", "metadata.yaml", "metadata.yml", "metadata.json" };

            foreach (var entry in _entries)
            {
                var fileName = Path.GetFileName(entry.Key);
                if (metadataFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>
        /// Opens a stream to read an entry's contents
        /// </summary>
        /// <param name="entry">The archive entry to read</param>
        /// <returns>A stream containing the entry's data</returns>
        private const long MaxEntrySize = 100 * 1024 * 1024; // 100MB per entry

        public Stream OpenEntryStream(IArchiveEntry entry)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ArchiveContext));

            if (entry.Size > MaxEntrySize)
                throw new InvalidOperationException($"Archive entry exceeds maximum size of {MaxEntrySize / (1024 * 1024)}MB: {entry.Key}");

            var memoryStream = _recyclableMemoryStreamManager?.GetStream() ?? new MemoryStream();
            using (var entryStream = entry.OpenEntryStream())
            {
                entryStream.CopyTo(memoryStream);
            }
            memoryStream.Position = 0;
            return memoryStream;
        }

        /// <summary>
        /// Opens a stream to read the first image entry (for thumbnails)
        /// </summary>
        /// <returns>A stream containing the first image, or null if no images</returns>
        public Stream? OpenFirstImageStream()
        {
            if (FirstImageEntry == null)
                return null;

            return OpenEntryStream(FirstImageEntry);
        }

        /// <summary>
        /// Opens a stream to read the metadata file
        /// </summary>
        /// <returns>A stream containing the metadata, or null if no metadata file</returns>
        public Stream? OpenMetadataStream()
        {
            if (MetadataEntry == null)
                return null;

            return OpenEntryStream(MetadataEntry);
        }

        /// <summary>
        /// Gets the file extension of the metadata file
        /// </summary>
        public string? MetadataFileExtension =>
            MetadataEntry != null ? Path.GetExtension(MetadataEntry.Key) : null;

        public void Dispose()
        {
            if (!_disposed)
            {
                _archive.Dispose();
                _disposed = true;
                _logger?.LogDebug("Archive context disposed: {FilePath}", _filePath);
            }
        }
    }
}