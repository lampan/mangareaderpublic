using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Utils;
using Microsoft.Extensions.Logging;
using SharpCompress.Archives;
using SkiaSharp;
using System.Text.RegularExpressions;

namespace MangaReaderAPI.Services;

public class MangaPageService : IMangaPageService
{
    private readonly ILogger<MangaPageService> _logger;
    private readonly Microsoft.IO.RecyclableMemoryStreamManager _recyclableMemoryStreamManager;
    private readonly IArchivePool _archivePool;
    private readonly ICacheService _cache;
    private readonly IMangaRepository _mangaRepository;
    private readonly string _tempPath;
    private readonly bool _enablePageCaching;
    private readonly TimeSpan _pageCacheDuration;

    public MangaPageService(
        ILogger<MangaPageService> logger,
        IArchivePool archivePool,
        ICacheService cache,
        IMangaRepository mangaRepository,
        IConfiguration configuration,
        Microsoft.IO.RecyclableMemoryStreamManager recyclableMemoryStreamManager)
    {
        _logger = logger;
        _archivePool = archivePool;
        _cache = cache;
        _mangaRepository = mangaRepository;
        _recyclableMemoryStreamManager = recyclableMemoryStreamManager;
        _tempPath = configuration.GetValue<string>("MangaPageService:TempPageDirectory")
                   ?? Path.Combine(Path.GetTempPath(), "MangaReaderV3", "Pages");

        // Page image caching configuration
        _enablePageCaching = configuration.GetValue("MangaPageService:EnablePageCaching", true);
        _pageCacheDuration = TimeSpan.FromMinutes(configuration.GetValue("MangaPageService:PageCacheDurationMinutes", 30));

        Directory.CreateDirectory(_tempPath);

        if (_enablePageCaching)
        {
            _logger.LogInformation("Page image caching enabled with duration {Duration}", _pageCacheDuration);
        }
    }

    public async Task<PageListResponse?> GetPageListAsync(int mangaId, CancellationToken ct = default)
    {
        var cacheKey = $"manga:{mangaId}:pages";
        var cached = await _cache.GetFromCacheAsync<PageListResponse>(cacheKey);
        if (cached != null) return cached;

        var manga = await _mangaRepository.GetByIdAsync(mangaId, false);
        if (manga == null || string.IsNullOrEmpty(manga.FilePath)) return null;

        using var archive = _archivePool.GetArchive(manga.FilePath);
        try
        {
            var imageExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp", ".bmp" };
            var entries = archive.Entries
                .Where(e => !e.IsDirectory && imageExtensions.Contains(Path.GetExtension(e.Key ?? "").ToLowerInvariant()))
                .Select(e => e.Key!)
                .OrderBy(e => e, new NaturalStringComparer())
                .ToList();

            var response = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = entries.Count,
                Pages = entries.Select((e, i) => new PageInfo { PageNumber = i + 1, FileName = e }).ToList()
            };

            await _cache.AddToCacheAsync(cacheKey, response, TimeSpan.FromHours(1));
            return response;
        }
        finally
        {
            _archivePool.ReturnArchive(manga.FilePath);
        }
    }

    public async Task<Stream?> GetPageStreamAsync(int mangaId, int pageNumber, CancellationToken ct = default)
    {
        return await GetPageStreamCoreAsync(mangaId, pageNumber, cacheResult: true, ct);
    }

    private async Task<Stream?> GetPageStreamCoreAsync(int mangaId, int pageNumber, bool cacheResult, CancellationToken ct)
    {
        var pageList = await GetPageListAsync(mangaId, ct);
        if (pageList == null || pageNumber < 1 || pageNumber > pageList.TotalPages) return null;

        // Try to get from Redis cache first
        if (_enablePageCaching && cacheResult)
        {
            var cacheKey = $"manga_page:{mangaId}:{pageNumber}";
            var cachedBytes = await _cache.GetBytesFromCacheAsync(cacheKey);
            if (cachedBytes != null)
            {
                _logger.LogDebug("Page cache hit for manga {MangaId} page {PageNumber}", mangaId, pageNumber);
                return new MemoryStream(cachedBytes);
            }
        }

        var pageInfo = pageList.Pages[pageNumber - 1];
        var manga = await _mangaRepository.GetByIdAsync(mangaId, false);
        if (manga == null || string.IsNullOrEmpty(manga.FilePath)) return null;

        using var archive = _archivePool.GetArchive(manga.FilePath);
        try
        {
            var entry = archive.Entries.FirstOrDefault(e => e.Key == pageInfo.FileName);
            if (entry == null) return null;

            // Use RecyclableMemoryStream to prevent LOH fragmentation during extraction.
            // IMPORTANT: Caller owns disposal of the returned stream. ASP.NET disposes it
            // after writing the response; internal callers (e.g., GetPageThumbnailStreamAsync)
            // must wrap it in a using block.
            var ms = _recyclableMemoryStreamManager.GetStream();
            using var entryStream = entry.OpenEntryStream();
            await entryStream.CopyToAsync(ms, ct);

            // Cache the page bytes in Redis (only for user-facing reads, not bulk pre-generation)
            if (_enablePageCaching && cacheResult)
            {
                var cacheKey = $"manga_page:{mangaId}:{pageNumber}";
                _cache.AddBytesToCacheAsync(cacheKey, ms.ToArray(), _pageCacheDuration)
                    .FireAndForget(_logger, $"Caching page {pageNumber} for manga {mangaId}");
                _logger.LogDebug("Cached page for manga {MangaId} page {PageNumber}", mangaId, pageNumber);
            }

            ms.Position = 0;
            return ms;
        }
        finally
        {
            _archivePool.ReturnArchive(manga.FilePath);
        }
    }

    public async Task<Stream?> GetPageThumbnailStreamAsync(int mangaId, int pageNumber, CancellationToken ct = default)
    {
        var thumbPath = Path.Combine(_tempPath, mangaId.ToString(), $"{pageNumber}.webp");
        if (File.Exists(thumbPath))
        {
            return new FileStream(thumbPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        // Use non-caching path for thumbnail generation to avoid large byte[] copies
        var fullStream = await GetPageStreamCoreAsync(mangaId, pageNumber, cacheResult: false, ct);
        if (fullStream == null) return null;

        using (fullStream)
        {
            return GenerateThumbnail(fullStream, thumbPath);
        }
    }

    /// <summary>
    /// Generates a WebP thumbnail from the full-size page stream and saves to disk.
    /// </summary>
    private MemoryStream? GenerateThumbnail(Stream sourceStream, string thumbPath)
    {
        try
        {
            using var skBitmap = SKBitmap.Decode(sourceStream);
            if (skBitmap == null) return null;

            // Only downscale — never upscale small source images (e.g. 5-10KB covers).
            // Upscaling degrades quality without adding information.
            var targetWidth = Math.Min(skBitmap.Width, 300);
            var targetHeight = (int)(skBitmap.Height * ((double)targetWidth / skBitmap.Width));

            using var resized = skBitmap.Resize(new SKImageInfo(targetWidth, targetHeight), SKSamplingOptions.Default);
            using var image = SKImage.FromBitmap(resized);
            using var data = image.Encode(SKEncodedImageFormat.Webp, 80);

            var thumbnailBytes = data.ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(thumbPath)!);
            File.WriteAllBytes(thumbPath, thumbnailBytes);

            return new MemoryStream(thumbnailBytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating thumbnail: {ThumbPath}", thumbPath);
            return null;
        }
    }

    /// <summary>
    /// Pre-generates page thumbnails for the first N pages of a manga.
    /// Opens the archive once and extracts all pages sequentially to minimize memory usage.
    /// </summary>
    public async Task<int> PreGeneratePageThumbnailsAsync(int mangaId, int pageCount = 10, CancellationToken ct = default)
    {
        var pageList = await GetPageListAsync(mangaId, ct);
        if (pageList == null || pageList.TotalPages == 0) return 0;

        var pagesToGenerate = Math.Min(pageCount, pageList.TotalPages);

        // Check which thumbnails actually need generating
        var pagesToProcess = new List<(int pageNumber, string fileName, string thumbPath)>();
        for (int i = 1; i <= pagesToGenerate; i++)
        {
            var thumbPath = Path.Combine(_tempPath, mangaId.ToString(), $"{i}.webp");
            if (!File.Exists(thumbPath))
            {
                pagesToProcess.Add((i, pageList.Pages[i - 1].FileName, thumbPath));
            }
        }

        if (pagesToProcess.Count == 0)
        {
            return pagesToGenerate; // All thumbnails already exist
        }

        var manga = await _mangaRepository.GetByIdAsync(mangaId, false);
        if (manga == null || string.IsNullOrEmpty(manga.FilePath)) return 0;

        var generatedCount = pagesToGenerate - pagesToProcess.Count; // Already existing count

        _logger.LogInformation("Pre-generating {Count} page thumbnails for manga {MangaId} ({Existing} already exist)",
            pagesToProcess.Count, mangaId, generatedCount);

        // Open the archive ONCE for all pages instead of per-page
        using var archive = _archivePool.GetArchive(manga.FilePath);
        try
        {
            var neededFileNames = pagesToProcess.Select(p => p.fileName).ToHashSet();
            var entries = archive.Entries
                .Where(e => !e.IsDirectory && neededFileNames.Contains(e.Key))
                .ToDictionary(e => e.Key!);

            foreach (var (pageNumber, fileName, thumbPath) in pagesToProcess)
            {
                if (ct.IsCancellationRequested) break;

                try
                {
                    if (!entries.TryGetValue(fileName, out var entry)) continue;

                    using var ms = _recyclableMemoryStreamManager.GetStream();
                    using var entryStream = entry.OpenEntryStream();
                    await entryStream.CopyToAsync(ms, ct);
                    ms.Position = 0;

                    using var thumbStream = GenerateThumbnail(ms, thumbPath);
                    if (thumbStream != null)
                    {
                        generatedCount++;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to pre-generate thumbnail for manga {MangaId} page {Page}", mangaId, pageNumber);
                }
            }
        }
        finally
        {
            _archivePool.ReturnArchive(manga.FilePath);
        }

        _logger.LogInformation("Pre-generated {Generated}/{Total} page thumbnails for manga {MangaId}",
            generatedCount, pagesToGenerate, mangaId);

        return generatedCount;
    }
}

public class NaturalStringComparer : IComparer<string>
{
    private static readonly Regex NumberRegex = new(@"\d+", RegexOptions.Compiled);

    public int Compare(string? x, string? y)
    {
        if (x == null || y == null) return 0;
        return NaturalSort(x, y);
    }

    public static int NaturalSort(string x, string y)
    {
        return NumberRegex.Replace(x, m => m.Value.PadLeft(10, '0'))
                    .CompareTo(NumberRegex.Replace(y, m => m.Value.PadLeft(10, '0')));
    }
}
