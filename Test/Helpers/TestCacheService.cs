using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MangaReaderAPI.Services.Interfaces;

namespace Test.Helpers
{
    /// <summary>
    /// In-memory implementation of ICacheService for testing
    /// </summary>
    public class TestCacheService : ICacheService
    {
        private readonly ConcurrentDictionary<string, object> _cache = new();
        private readonly ConcurrentDictionary<string, DateTime> _expirations = new();

        public Task<T?> GetFromCacheAsync<T>(string key)
        {
            CleanExpiredItems();

            if (_cache.TryGetValue(key, out var value) && value is T typedValue)
            {
                return Task.FromResult<T?>(typedValue);
            }

            return Task.FromResult<T?>(default);
        }

        public Task AddToCacheAsync<T>(string key, T item, TimeSpan? slidingExpiration = null)
        {
            _cache[key] = item!;

            if (slidingExpiration.HasValue)
            {
                _expirations[key] = DateTime.UtcNow.Add(slidingExpiration.Value);
            }

            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key)
        {
            _cache.TryRemove(key, out _);
            _expirations.TryRemove(key, out _);

            return Task.CompletedTask;
        }

        public Task InvalidateCacheAsync()
        {
            _cache.Clear();
            _expirations.Clear();
            return Task.CompletedTask;
        }

        public Task<int> InvalidateCachePatternAsync(string pattern)
        {
            if (string.IsNullOrEmpty(pattern))
            {
                return Task.FromResult(0);
            }

            var count = 0;
            var keysToRemove = _cache.Keys
                .Where(k => k.StartsWith(pattern, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (_cache.TryRemove(key, out _))
                {
                    _expirations.TryRemove(key, out _);
                    count++;
                }
            }

            return Task.FromResult(count);
        }

        public Task<int> PruneCacheAsync(int maxItems = 1000)
        {
            if (_cache.Count <= maxItems)
            {
                return Task.FromResult(0);
            }

            var count = 0;
            var itemsToRemove = _cache.Count - maxItems;
            var keysToRemove = _cache.Keys.Take(itemsToRemove).ToList();

            foreach (var key in keysToRemove)
            {
                if (_cache.TryRemove(key, out _))
                {
                    _expirations.TryRemove(key, out _);
                    count++;
                }
            }

            return Task.FromResult(count);
        }

        public Task AddBytesToCacheAsync(string key, byte[] data, TimeSpan? slidingExpiration = null)
        {
            _cache[key] = data;

            if (slidingExpiration.HasValue)
            {
                _expirations[key] = DateTime.UtcNow.Add(slidingExpiration.Value);
            }

            return Task.CompletedTask;
        }

        public Task<byte[]?> GetBytesFromCacheAsync(string key)
        {
            CleanExpiredItems();

            if (_cache.TryGetValue(key, out var value) && value is byte[] bytes)
            {
                return Task.FromResult<byte[]?>(bytes);
            }

            return Task.FromResult<byte[]?>(null);
        }

        private void CleanExpiredItems()
        {
            var now = DateTime.UtcNow;
            foreach (var key in _expirations.Keys)
            {
                if (_expirations.TryGetValue(key, out var expiration) && expiration < now)
                {
                    _cache.TryRemove(key, out _);
                    _expirations.TryRemove(key, out _);
                }
            }
        }
    }
}