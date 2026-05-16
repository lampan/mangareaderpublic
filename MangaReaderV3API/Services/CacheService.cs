namespace MangaReaderAPI.Services;

using System.Buffers;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Utils;
using Microsoft.Extensions.Caching.Distributed;

public partial class CacheService : ICacheService, IDisposable
{
    private readonly IDistributedCache _distributedCache;
    private readonly Microsoft.IO.RecyclableMemoryStreamManager _recyclableMemoryStreamManager;
    private readonly ILogger<CacheService> _logger;
    private readonly IPerformanceMetricsService _metrics;
    private readonly ISystemConfigService? _configService;
    private readonly ConcurrentDictionary<string, byte> _cacheKeys = new();
    private readonly SemaphoreSlim _cacheSemaphore = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly bool _useCompression;
    private int MaxTrackedKeys => _configService?.GetValue("Cache.PruneMaxItems", 1000) ?? 1000;
    private bool _disposed;

    public CacheService(
        IDistributedCache distributedCache,
        ILogger<CacheService> logger,
        IPerformanceMetricsService metrics,
        Microsoft.IO.RecyclableMemoryStreamManager recyclableMemoryStreamManager,
        ISystemConfigService? configService = null)
    {
        _distributedCache = distributedCache;
        _logger = logger;
        _metrics = metrics;
        _recyclableMemoryStreamManager = recyclableMemoryStreamManager;
        _configService = configService;
        _useCompression = true; // Enable compression by default

        // Create optimized JSON options once
        _jsonOptions = new JsonSerializerOptions
        {
            Converters = { new JsonStringEnumConverter() },
            ReferenceHandler = ReferenceHandler.Preserve,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false, // Ensure JSON is not indented for smaller size
            AllowTrailingCommas = true, // More lenient parsing
            ReadCommentHandling = JsonCommentHandling.Skip, // Skip comments
            PropertyNameCaseInsensitive = true, // Case insensitive property matching
        };

        // Add type-specific converters
        _jsonOptions.Converters.Add(new TupleListConverter());
        _jsonOptions.Converters.Add(new MangaSearchDtoCollectionIntTupleConverter());
        _jsonOptions.Converters.Add(new MangaDtoConverter());
        _jsonOptions.Converters.Add(new MangaConverter());
    }

    public async Task AddToCacheAsync<T>(string key, T item, TimeSpan? slidingExpiration = null)
    {
        using var perfTimer = _metrics.MeasureOperation($"Cache_Add_{typeof(T).Name}");

        byte[] serializedData;

        try
        {
            // Serialize to byte array directly
            serializedData = JsonSerializer.SerializeToUtf8Bytes(item, _jsonOptions);

            // Compress if enabled and data is large enough to benefit
            if (_useCompression && serializedData.Length > 1024)
            {
                serializedData = CompressData(serializedData);
                key = $"compressed:{key}";
            }
        }
        catch (ObjectDisposedException)
        {
            // Cache is disposed, likely during shutdown. Ignore.
            return;
        }
        catch (Exception ex)
        {
            LogSerializationError(_logger, key, ex);
            _metrics.RecordMetric("Cache_Serialization_Errors", 1);
            return;
        }

        var cacheOptions = new DistributedCacheEntryOptions
        {
            SlidingExpiration = slidingExpiration ?? TimeSpan.FromMinutes(5)
        };

        // Remove existing item if it exists
        await _distributedCache.RemoveAsync(key);

        // Add the new item
        await _distributedCache.SetAsync(key, serializedData, cacheOptions);
        _cacheKeys.TryAdd(key, 1); // Mark the key as added
        PruneStaleKeys();

        LogCacheAdd(_logger, key, typeof(T).Name, serializedData.Length);
    }

    /// <summary>
    /// Prunes stale key references when the tracking dictionary exceeds max size.
    /// This prevents unbounded memory growth from tracking cache keys.
    /// </summary>
    private void PruneStaleKeys()
    {
        if (_cacheKeys.Count <= MaxTrackedKeys) return;

        // Remove 10% of tracked keys to avoid frequent pruning
        var keysToRemove = _cacheKeys.Keys.Take(_cacheKeys.Count / 10).ToList();
        foreach (var key in keysToRemove)
        {
            _cacheKeys.TryRemove(key, out _);
        }

        _logger.LogInformation("Pruned {Count} stale cache key references", keysToRemove.Count);
    }

    public async Task<T?> GetFromCacheAsync<T>(string key)
    {
        using var perfTimer = _metrics.MeasureOperation($"Cache_Get_{typeof(T).Name}");

        var (cachedData, actualKey, isCompressed) = await GetRawCacheDataAsync(key);

        if (cachedData == null)
        {
            LogCacheMiss(_logger, key);
            _metrics.RecordMetric("Cache_Misses", 1);
            return default;
        }

        _metrics.RecordMetric("Cache_Hits", 1);

        try
        {
            // Decompress if needed
            if (isCompressed)
            {
                cachedData = DecompressData(cachedData);
            }

            // Deserialize directly from bytes
            return JsonSerializer.Deserialize<T>(cachedData, _jsonOptions);
        }
        catch (JsonException ex)
        {
            LogDeserializationError(_logger, actualKey, ex);
            _metrics.RecordMetric("Cache_Errors", 1);
            return default;
        }
    }

    public async Task RemoveAsync(string key)
    {
        using var perfTimer = _metrics.MeasureOperation("Cache_Remove");

        // Remove plain key
        await _distributedCache.RemoveAsync(key);
        _cacheKeys.TryRemove(key, out _);

        // Remove compressed key
        var compressedKey = $"compressed:{key}";
        await _distributedCache.RemoveAsync(compressedKey);
        _cacheKeys.TryRemove(compressedKey, out _);

        LogInvalidatedKey(_logger, key);
    }

    /// <summary>
    /// Retrieves raw cache data, trying both plain and compressed keys.
    /// Returns the data, the actual key used, and whether it's compressed.
    /// </summary>
    private async Task<(byte[]? data, string actualKey, bool isCompressed)> GetRawCacheDataAsync(string key)
    {
        // First try the plain key
        var data = await _distributedCache.GetAsync(key);

        if (data != null)
        {
            bool compressed = key.StartsWith("compressed:", StringComparison.Ordinal);
            return (data, key, compressed);
        }

        // If not found and doesn't already have compressed prefix, try with compressed prefix
        if (!key.StartsWith("compressed:", StringComparison.Ordinal))
        {
            var compressedKey = $"compressed:{key}";
            data = await _distributedCache.GetAsync(compressedKey);
            if (data != null)
            {
                _cacheKeys.TryAdd(compressedKey, 1);
                return (data, compressedKey, true);
            }
        }

        return (null, key, false);
    }

    private byte[] CompressData(byte[] data)
    {
        if (data.Length < 1024) // Don't compress small data
            return data;

        using var outputStream = _recyclableMemoryStreamManager.GetStream();
        using (var gzipStream = new GZipStream(outputStream, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzipStream.Write(data, 0, data.Length);
        }
        return outputStream.ToArray();
    }

    private byte[] DecompressData(byte[] compressedData)
    {
        // Check if data is compressed (GZip header starts with 0x1F 0x8B)
        if (compressedData.Length < 2 || compressedData[0] != 0x1F || compressedData[1] != 0x8B)
            return compressedData;

        using var inputStream = new MemoryStream(compressedData); // Input is fixed size, MemoryStream is fine here as it wraps the array
        using var outputStream = _recyclableMemoryStreamManager.GetStream();
        using (var gzipStream = new GZipStream(inputStream, CompressionMode.Decompress, leaveOpen: true))
        {
            gzipStream.CopyTo(outputStream);
        }
        return outputStream.ToArray();
    }

    public async Task InvalidateCacheAsync()
    {
        using var perfTimer = _metrics.MeasureOperation("Cache_Invalidation");

        await _cacheSemaphore.WaitAsync();
        try
        {
            var keyCount = _cacheKeys.Count;
            foreach (var key in _cacheKeys.Keys)
            {
                await _distributedCache.RemoveAsync(key);
                LogInvalidatedKey(_logger, key);
            }

            _cacheKeys.Clear();
            LogInvalidatedCount(_logger, keyCount);
            _metrics.RecordMetric("Cache_Keys_Invalidated", keyCount);
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>
    /// Invalidates cache entries that match a specific pattern
    /// </summary>
    /// <param name="pattern">The pattern to match against cache keys</param>
    /// <returns>The number of invalidated keys</returns>
    public async Task<int> InvalidateCachePatternAsync(string pattern)
    {
        using var perfTimer = _metrics.MeasureOperation("Cache_Pattern_Invalidation");

        if (string.IsNullOrEmpty(pattern))
        {
            LogInvalidateEmptyPattern(_logger);
            return 0;
        }

        await _cacheSemaphore.WaitAsync();
        try
        {
            // Also check for compressed keys (prefixed with "compressed:")
            var compressedPattern = $"compressed:{pattern}";
            List<string> keysToInvalidate = [.. _cacheKeys.Keys
                .Where(k => k.StartsWith(pattern, StringComparison.OrdinalIgnoreCase)
                         || k.StartsWith(compressedPattern, StringComparison.OrdinalIgnoreCase))];

            // ALSO directly remove the exact pattern and its compressed variant from Redis
            // This handles cases where Redis has cached data but _cacheKeys doesn't track it
            // (e.g., after API restart while Redis persists)
            if (!keysToInvalidate.Contains(pattern))
            {
                await _distributedCache.RemoveAsync(pattern);
                _cacheKeys.TryRemove(pattern, out _);
            }
            if (!keysToInvalidate.Contains(compressedPattern))
            {
                await _distributedCache.RemoveAsync(compressedPattern);
                _cacheKeys.TryRemove(compressedPattern, out _);
            }

            LogInvalidatingPattern(_logger, keysToInvalidate.Count, pattern);

            foreach (var key in keysToInvalidate)
            {
                await _distributedCache.RemoveAsync(key);
                _cacheKeys.TryRemove(key, out _);
                LogInvalidatedKey(_logger, key);
            }

            _metrics.RecordMetric("Cache_Pattern_Keys_Invalidated", keysToInvalidate.Count + 2);
            return keysToInvalidate.Count;
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>
    /// Prunes the cache to stay under a memory limit
    /// </summary>
    /// <param name="maxItems">Maximum number of items to keep in cache</param>
    /// <returns>Number of items removed</returns>
    public async Task<int> PruneCacheAsync(int maxItems = 1000)
    {
        using var perfTimer = _metrics.MeasureOperation("Cache_Pruning");

        if (_cacheKeys.Count <= maxItems)
        {
            return 0;
        }

        await _cacheSemaphore.WaitAsync();
        try
        {
            // Calculate how many items to remove
            int itemsToRemove = _cacheKeys.Count - maxItems;
            if (itemsToRemove <= 0) return 0;

            // Take the first N items to remove
            List<string> keysToRemove = [.. _cacheKeys.Keys.Take(itemsToRemove)];

            LogPruningCache(_logger, keysToRemove.Count, maxItems);

            foreach (var key in keysToRemove)
            {
                await _distributedCache.RemoveAsync(key);
                _cacheKeys.TryRemove(key, out _);
                LogPrunedKey(_logger, key);
            }

            _metrics.RecordMetric("Cache_Items_Pruned", keysToRemove.Count);
            return keysToRemove.Count;
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>
    /// Adds raw bytes to cache (for binary data like images).
    /// Uses compression for data larger than 1KB.
    /// </summary>
    public async Task AddBytesToCacheAsync(string key, byte[] data, TimeSpan? slidingExpiration = null)
    {
        using var perfTimer = _metrics.MeasureOperation("Cache_Add_Bytes");

        try
        {
            var dataToStore = data;
            var actualKey = key;

            // Skip compression for raw byte data — it's typically already-compressed
            // images (JPEG/WebP/PNG) where GZip adds CPU overhead for <5% size reduction

            var cacheOptions = new DistributedCacheEntryOptions
            {
                SlidingExpiration = slidingExpiration ?? TimeSpan.FromMinutes(_configService?.GetValue("Cache.SlidingExpirationMinutes", 30) ?? 30)
            };

            await _distributedCache.SetAsync(actualKey, dataToStore, cacheOptions);
            _cacheKeys.TryAdd(actualKey, 1);

            LogCacheAddBytes(_logger, key, data.Length, dataToStore.Length);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding bytes to cache for key {Key}", key);
            _metrics.RecordMetric("Cache_Bytes_Errors", 1);
        }
    }

    /// <summary>
    /// Gets raw bytes from cache.
    /// </summary>
    public async Task<byte[]?> GetBytesFromCacheAsync(string key)
    {
        using var perfTimer = _metrics.MeasureOperation("Cache_Get_Bytes");

        var (cachedData, _, isCompressed) = await GetRawCacheDataAsync(key);

        if (cachedData == null)
        {
            _metrics.RecordMetric("Cache_Bytes_Misses", 1);
            return null;
        }

        _metrics.RecordMetric("Cache_Bytes_Hits", 1);

        // Decompress if needed
        if (isCompressed)
        {
            cachedData = DecompressData(cachedData);
        }

        return cachedData;
    }

    [LoggerMessage(EventId = 11, Level = LogLevel.Debug, Message = "Added bytes to cache with key {Key}, original size: {OriginalSize} bytes, stored size: {StoredSize} bytes")]
    static partial void LogCacheAddBytes(ILogger logger, string key, int originalSize, int storedSize);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cacheSemaphore.Dispose();
        GC.SuppressFinalize(this);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Error serializing item for cache key {Key}")]
    static partial void LogSerializationError(ILogger logger, string key, Exception ex);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "Added item to cache with key {Key} and type {Type}, size: {Size} bytes")]
    static partial void LogCacheAdd(ILogger logger, string key, string type, long size);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Cache miss for key {Key}")]
    static partial void LogCacheMiss(ILogger logger, string key);

    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Error deserializing cached data for key {Key}")]
    static partial void LogDeserializationError(ILogger logger, string key, Exception ex);

    [LoggerMessage(EventId = 5, Level = LogLevel.Debug, Message = "Invalidated cache key {Key}")]
    static partial void LogInvalidatedKey(ILogger logger, string key);

    [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "Invalidated {Count} cache keys")]
    static partial void LogInvalidatedCount(ILogger logger, int count);

    [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "Cannot invalidate cache with empty pattern")]
    static partial void LogInvalidateEmptyPattern(ILogger logger);

    [LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "Invalidating {Count} cache keys matching pattern: {Pattern}")]
    static partial void LogInvalidatingPattern(ILogger logger, int count, string pattern);

    [LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Pruning cache: removing {Count} items to stay under limit of {MaxItems}")]
    static partial void LogPruningCache(ILogger logger, int count, int maxItems);

    [LoggerMessage(EventId = 10, Level = LogLevel.Debug, Message = "Pruned cache key {Key}")]
    static partial void LogPrunedKey(ILogger logger, string key);
}