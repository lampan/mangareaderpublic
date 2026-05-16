namespace MangaReaderAPI.Services.Interfaces
{
    public interface ICacheService
    {
        Task AddToCacheAsync<T>(string key, T item, TimeSpan? slidingExpiration = null);
        Task<T?> GetFromCacheAsync<T>(string key);
        Task RemoveAsync(string key);
        Task InvalidateCacheAsync();
        Task<int> InvalidateCachePatternAsync(string pattern);
        Task<int> PruneCacheAsync(int maxItems = 1000);

        /// <summary>
        /// Adds raw bytes to cache (for binary data like images).
        /// </summary>
        Task AddBytesToCacheAsync(string key, byte[] data, TimeSpan? slidingExpiration = null);

        /// <summary>
        /// Gets raw bytes from cache.
        /// </summary>
        Task<byte[]?> GetBytesFromCacheAsync(string key);
    }
}