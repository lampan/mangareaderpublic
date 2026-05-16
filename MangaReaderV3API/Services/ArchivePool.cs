using System.Collections.Concurrent;
using SharpCompress.Archives;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System.IO.MemoryMappedFiles;

namespace MangaReaderAPI.Services;

public interface IArchivePool : IDisposable
{
    /// <summary>
    /// Gets a shared MemoryMappedFile for the archive. Use this to create private streams.
    /// </summary>
    MemoryMappedFile GetMemoryMappedFile(string filePath);

    /// <summary>
    /// For legacy/compatibility: Opens a private archive instance from a memory-mapped view.
    /// </summary>
    IArchive GetArchive(string filePath);

    void ReturnArchive(string filePath);

    /// <summary>
    /// Gets the current number of warm files in the pool.
    /// </summary>
    int WarmFileCount { get; }

    /// <summary>
    /// Gets the maximum number of warm files allowed in the pool.
    /// </summary>
    int MaxWarmFiles { get; }
}

/// <summary>
/// A singleton pool that keeps MemoryMappedFile handles "warm" for fast, concurrent access.
/// Concurrency model: ReferenceCount uses -1 as a "disposed" sentinel.
/// - PrunePool atomically transitions 0 → -1 via CompareExchange before disposing.
/// - GetMemoryMappedFile increments then checks; if result ≤ 0 the entry was disposed, so it undoes and retries.
/// - ReturnArchive decrements; if the entry was removed from pool and refcount reaches 0, it disposes.
/// </summary>
public class ArchivePool : IArchivePool
{
    private readonly ILogger<ArchivePool> _logger;
    private readonly ConcurrentDictionary<string, MmfEntry> _pool = new();
    private readonly int _maxWarmFiles;

    public int WarmFileCount => _pool.Count;
    public int MaxWarmFiles => _maxWarmFiles;

    public ArchivePool(ILogger<ArchivePool> logger, IConfiguration configuration)
    {
        _logger = logger;
        _maxWarmFiles = configuration.GetValue("ArchivePool:MaxWarmFiles", 20);
        _logger.LogInformation("ArchivePool initialized with MaxWarmFiles={MaxWarmFiles}", _maxWarmFiles);
    }

    public MemoryMappedFile GetMemoryMappedFile(string filePath)
    {
        // Fast path: entry already pooled. Increment refcount, then verify it wasn't disposed.
        if (_pool.TryGetValue(filePath, out var entry))
        {
            var newRef = Interlocked.Increment(ref entry.ReferenceCount);
            if (newRef > 0)
            {
                // Successfully acquired — entry is alive
                entry.LastAccessed = DateTime.UtcNow;
                return entry.Mmf;
            }
            // Entry was disposed (was -1, now 0) — undo increment and fall through to create
            Interlocked.Decrement(ref entry.ReferenceCount);
        }

        _logger.LogDebug("Mapping archive to memory: {FilePath}", filePath);

        if (_pool.Count >= _maxWarmFiles)
        {
            PrunePool();
        }

        // Retry loop handles the rare case where TryAdd fails (another thread added it)
        // and TryGetValue also fails (it was pruned between the two calls).
        const int maxAttempts = 5;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var mmf = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);

            var newEntry = new MmfEntry
            {
                Mmf = mmf,
                LastAccessed = DateTime.UtcNow,
                ReferenceCount = 1
            };

            if (_pool.TryAdd(filePath, newEntry))
            {
                return mmf;
            }

            // Another thread won the race — dispose our duplicate and try to use theirs
            mmf.Dispose();
            if (_pool.TryGetValue(filePath, out var existing))
            {
                var newRef = Interlocked.Increment(ref existing.ReferenceCount);
                if (newRef > 0)
                {
                    existing.LastAccessed = DateTime.UtcNow;
                    return existing.Mmf;
                }
                // Existing entry was disposed — undo and retry
                Interlocked.Decrement(ref existing.ReferenceCount);
            }

            _logger.LogDebug("Pool entry for {FilePath} vanished between add and get, retrying (attempt {Attempt})", filePath, attempt + 1);
        }

        // Exhausted retries — this is astronomically unlikely (requires repeated add/prune races).
        // Throw rather than returning an untracked handle that would leak.
        throw new InvalidOperationException($"Unable to pool MemoryMappedFile for '{filePath}' after {maxAttempts} attempts due to extreme pool contention");
    }

    public IArchive GetArchive(string filePath)
    {
        var mmf = GetMemoryMappedFile(filePath);
        // Create a private stream view for this specific archive instance
        var stream = mmf.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);
        return ArchiveFactory.Open(stream);
    }

    public void ReturnArchive(string filePath)
    {
        if (_pool.TryGetValue(filePath, out var entry))
        {
            var newValue = Interlocked.Decrement(ref entry.ReferenceCount);
            if (newValue < 0)
            {
                Interlocked.Exchange(ref entry.ReferenceCount, 0);
            }
        }
    }

    private void PrunePool()
    {
        // Find an unreferenced entry to evict (O(n) scan with MinBy)
        var candidate = _pool
            .Where(x => Volatile.Read(ref x.Value.ReferenceCount) == 0)
            .MinBy(x => x.Value.LastAccessed);

        if (candidate.Key == null)
            return;

        // Remove from pool first so no new TryGetValue can find it
        if (!_pool.TryRemove(candidate.Key, out var entry))
            return;

        // Atomically transition refcount 0 → -1 to claim disposal rights.
        // If CAS fails, another thread acquired the entry (via a stale reference from TryGetValue
        // that ran before our TryRemove). In that case we do NOT re-add to pool — the entry is
        // already removed, the caller's MMF access is safe (not disposed), and the handle will be
        // cleaned up by GC finalization when all references go out of scope. Re-adding would risk
        // orphaning the entry with a permanently stuck refcount (ReturnArchive looks up by key and
        // may have already been a no-op since the entry was removed).
        if (Interlocked.CompareExchange(ref entry.ReferenceCount, -1, 0) == 0)
        {
            _logger.LogDebug("Pruning MMF from pool: {FilePath}", candidate.Key);
            entry.Mmf.Dispose();
        }
        else
        {
            _logger.LogDebug("Skipped pruning {FilePath} — acquired by another thread after removal", candidate.Key);
        }
    }

    public void Dispose()
    {
        foreach (var kvp in _pool)
        {
            // Mark as disposed to prevent any concurrent acquisition
            Interlocked.Exchange(ref kvp.Value.ReferenceCount, -1);
            kvp.Value.Mmf.Dispose();
        }
        _pool.Clear();
        GC.SuppressFinalize(this);
    }

    private sealed class MmfEntry
    {
        public required MemoryMappedFile Mmf { get; init; }
        public DateTime LastAccessed { get; set; }
        /// <summary>
        /// Reference count. 0 = idle, >0 = in use, -1 = disposed (sentinel).
        /// PrunePool uses CAS(0 → -1) to claim disposal. GetMemoryMappedFile checks after Increment.
        /// </summary>
        public int ReferenceCount;
    }
}
