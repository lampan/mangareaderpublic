using System.Text.Json;
using Microsoft.JSInterop;

namespace MangaReaderV3Web.BlazorApp.Client.Services
{
    public interface ILocalStorageCacheService
    {
        /// <summary>
        /// Gets a cached item from localStorage if it exists and hasn't expired.
        /// </summary>
        Task<T?> GetAsync<T>(string key) where T : class;

        /// <summary>
        /// Sets a cached item in localStorage with optional expiry.
        /// </summary>
        Task SetAsync<T>(string key, T value, TimeSpan? expiry = null) where T : class;

        /// <summary>
        /// Removes a cached item from localStorage.
        /// </summary>
        Task RemoveAsync(string key);

        /// <summary>
        /// Gets all keys matching a prefix.
        /// </summary>
        Task<List<string>> GetKeysAsync(string prefix);

        /// <summary>
        /// Removes all keys matching a prefix, keeping only the most recent N entries.
        /// </summary>
        Task TrimKeysAsync(string prefix, int keepCount);
    }

    public class LocalStorageCacheService : ILocalStorageCacheService
    {
        private readonly IJSRuntime _jsRuntime;
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public LocalStorageCacheService(IJSRuntime jsRuntime)
        {
            _jsRuntime = jsRuntime;
        }

        public async Task<T?> GetAsync<T>(string key) where T : class
        {
            if (!OperatingSystem.IsBrowser()) return null;

            try
            {
                var json = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", key);
                if (string.IsNullOrEmpty(json))
                    return null;

                var wrapper = JsonSerializer.Deserialize<CacheWrapper<T>>(json, JsonOptions);
                if (wrapper == null)
                    return null;

                // Check expiry
                if (wrapper.ExpiresAt.HasValue && wrapper.ExpiresAt.Value < DateTime.UtcNow)
                {
                    // Expired - remove and return null
                    await RemoveAsync(key);
                    return null;
                }

                return wrapper.Data;
            }
            catch
            {
                return null;
            }
        }

        public async Task SetAsync<T>(string key, T value, TimeSpan? expiry = null) where T : class
        {
            if (!OperatingSystem.IsBrowser()) return;

            try
            {
                var wrapper = new CacheWrapper<T>
                {
                    Data = value,
                    CachedAt = DateTime.UtcNow,
                    ExpiresAt = expiry.HasValue ? DateTime.UtcNow.Add(expiry.Value) : null
                };

                var json = JsonSerializer.Serialize(wrapper, JsonOptions);
                await _jsRuntime.InvokeVoidAsync("localStorage.setItem", key, json);
            }
            catch
            {
                // Silently fail - caching is not critical
            }
        }

        public async Task RemoveAsync(string key)
        {
            if (!OperatingSystem.IsBrowser()) return;

            try
            {
                await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", key);
            }
            catch
            {
                // Silently fail
            }
        }

        public async Task<List<string>> GetKeysAsync(string prefix)
        {
            if (!OperatingSystem.IsBrowser()) return [];

            try
            {
                // Use JS to get all keys with prefix
                var keys = await _jsRuntime.InvokeAsync<List<string>>("eval", $@"
                    (function() {{
                        var keys = [];
                        for (var i = 0; i < localStorage.length; i++) {{
                            var key = localStorage.key(i);
                            if (key && key.startsWith('{prefix}')) {{
                                keys.push(key);
                            }}
                        }}
                        return keys;
                    }})()
                ");
                return keys ?? [];
            }
            catch
            {
                return [];
            }
        }

        public async Task TrimKeysAsync(string prefix, int keepCount)
        {
            if (!OperatingSystem.IsBrowser()) return;

            try
            {
                var keys = await GetKeysAsync(prefix);
                if (keys.Count <= keepCount)
                    return;

                // Get timestamps for each key and sort by age
                var keyTimestamps = new List<(string Key, DateTime CachedAt)>();
                foreach (var key in keys)
                {
                    var json = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", key);
                    if (!string.IsNullOrEmpty(json))
                    {
                        try
                        {
                            var doc = JsonDocument.Parse(json);
                            if (doc.RootElement.TryGetProperty("cachedAt", out var cachedAtProp))
                            {
                                var cachedAt = cachedAtProp.GetDateTime();
                                keyTimestamps.Add((key, cachedAt));
                            }
                        }
                        catch
                        {
                            // Can't parse - mark as old
                            keyTimestamps.Add((key, DateTime.MinValue));
                        }
                    }
                }

                // Sort by timestamp descending (newest first), then remove old ones
                var keysToRemove = keyTimestamps
                    .OrderByDescending(x => x.CachedAt)
                    .Skip(keepCount)
                    .Select(x => x.Key)
                    .ToList();

                foreach (var key in keysToRemove)
                {
                    await RemoveAsync(key);
                }
            }
            catch
            {
                // Silently fail
            }
        }

        private sealed class CacheWrapper<T>
        {
            public T? Data { get; set; }
            public DateTime CachedAt { get; set; }
            public DateTime? ExpiresAt { get; set; }
        }
    }
}
