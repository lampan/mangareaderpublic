using System.Collections.Concurrent;
using MangaReaderV3Web.Generated;

namespace MangaReaderV3Web.BlazorApp.Client.Services
{
    public class MangaTransferService
    {
        public MangaDTO? CurrentManga { get; set; }

        // Cache key: {searchText}_{page}_{pageSize}
        // Keep timestamped entries so list data cannot stay stale forever.
        public ConcurrentDictionary<string, CachedLibraryEntry> LibraryCache { get; } = new();
        private static readonly TimeSpan LibraryCacheStaleThreshold = TimeSpan.FromSeconds(30);

        // LRU Cache for manga details (max 150 items)
        // Uses LinkedListNode references for O(1) removal instead of O(n) LinkedList.Remove(value)
        private readonly LinkedList<int> _lruOrder = new();
        private readonly Dictionary<int, CachedEntry> _detailsCache = new();
        private readonly object _cacheLock = new();
        private const int MaxCacheSize = 150;
        private static readonly TimeSpan StaleThreshold = TimeSpan.FromMinutes(5);

        // Combined entry storing both the cached manga and its LRU node for O(1) operations
        private record CachedEntry(MangaDTO Manga, DateTime CachedAt, LinkedListNode<int> Node);

        // Keep old record for backward compatibility if needed externally
        public record CachedMangaEntry(MangaDTO Manga, DateTime CachedAt);
        public record CachedLibraryEntry(PagedResultOfMangaDTO Result, DateTime CachedAt);

        public bool TryGetFreshLibraryResult(string key, out PagedResultOfMangaDTO? result)
        {
            result = null;

            if (!LibraryCache.TryGetValue(key, out var entry))
            {
                return false;
            }

            if (DateTime.UtcNow - entry.CachedAt > LibraryCacheStaleThreshold)
            {
                LibraryCache.TryRemove(key, out _);
                return false;
            }

            result = entry.Result;
            return true;
        }

        public void SetLibraryResult(string key, PagedResultOfMangaDTO result)
        {
            LibraryCache[key] = new CachedLibraryEntry(result, DateTime.UtcNow);
        }

        /// <summary>
        /// Gets a cached manga by ID, or null if not cached.
        /// Updates LRU order on access using O(1) node removal.
        /// </summary>
        public MangaDTO? GetCachedManga(int mangaId)
        {
            lock (_cacheLock)
            {
                if (_detailsCache.TryGetValue(mangaId, out var entry))
                {
                    // Move to front of LRU using O(1) node removal
                    _lruOrder.Remove(entry.Node);
                    var newNode = _lruOrder.AddFirst(mangaId);
                    _detailsCache[mangaId] = entry with { Node = newNode };
                    return entry.Manga;
                }
            }
            return null;
        }

        /// <summary>
        /// Checks if cached manga is stale (older than 5 minutes) or not cached.
        /// </summary>
        public bool IsCacheStale(int mangaId)
        {
            lock (_cacheLock)
            {
                if (_detailsCache.TryGetValue(mangaId, out var entry))
                {
                    return DateTime.UtcNow - entry.CachedAt > StaleThreshold;
                }
            }
            return true; // Not cached = stale
        }

        /// <summary>
        /// Caches a manga, evicting the oldest entry if at capacity.
        /// Also updates CurrentManga for backward compatibility.
        /// Uses O(1) node operations for LRU management.
        /// </summary>
        public void CacheManga(MangaDTO manga)
        {
            if (manga == null) return;

            lock (_cacheLock)
            {
                // Remove if exists using O(1) node removal (will re-add at front)
                if (_detailsCache.TryGetValue(manga.MangaId, out var existingEntry))
                {
                    _lruOrder.Remove(existingEntry.Node);
                    _detailsCache.Remove(manga.MangaId);
                }

                // Evict oldest if at capacity
                while (_lruOrder.Count >= MaxCacheSize)
                {
                    var oldestId = _lruOrder.Last!.Value;
                    _lruOrder.RemoveLast();
                    _detailsCache.Remove(oldestId);
                }

                // Add new entry with node reference for O(1) future removal
                var node = _lruOrder.AddFirst(manga.MangaId);
                _detailsCache[manga.MangaId] = new CachedEntry(manga, DateTime.UtcNow, node);
            }

            // Also update CurrentManga for backward compatibility
            CurrentManga = manga;
        }

        /// <summary>
        /// Invalidates a cached manga entry (e.g., after editing).
        /// Uses O(1) node removal.
        /// </summary>
        public void InvalidateManga(int mangaId)
        {
            lock (_cacheLock)
            {
                if (_detailsCache.TryGetValue(mangaId, out var entry))
                {
                    _lruOrder.Remove(entry.Node);
                    _detailsCache.Remove(mangaId);
                }
            }
        }

        /// <summary>
        /// Gets the number of cached manga entries (for debugging).
        /// </summary>
        public int CacheCount
        {
            get
            {
                lock (_cacheLock)
                {
                    return _detailsCache.Count;
                }
            }
        }
    }
}
