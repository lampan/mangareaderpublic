using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Repositories
{
    public interface IMangaSourceRepository
    {
        Task<MangaSource?> GetSourceAsync(int mangaId, string sourceName);
        Task<IEnumerable<MangaSourceDTO>> GetSourcesForMangaAsync(int mangaId);
        Task<MangaSource> AddSourceAsync(int mangaId, string sourceName, string? sourceId = null, string? sourceUrl = null);
        Task<MangaSource?> UpdateSyncStatusAsync(int sourceId, SourceSyncStatus status, string? error = null, bool metadataApplied = false);
        Task<bool> DeleteSourceAsync(int sourceId);
        Task<IEnumerable<int>> GetMangaIdsWithoutSourceAsync(string sourceName, int limit = 100);
        Task<IEnumerable<int>> GetMangaIdsWithFailedSyncAsync(string sourceName, int limit = 100);
        /// <summary>
        /// Returns manga IDs that have a terminal sync status (Success, Failed, NotFound).
        /// Used to skip already-decided manga in "fetch missing" runs.
        /// </summary>
        Task<HashSet<int>> GetMangaIdsWithTerminalStatusAsync(string sourceName);
        /// <summary>
        /// Deletes Failed source entries whose error message contains a rate-limit indicator (e.g. "429").
        /// These were incorrectly marked as permanent failures due to transient API rate limiting.
        /// Returns the number of entries cleared.
        /// </summary>
        Task<int> ResetRateLimitedFailuresAsync(string sourceName);
    }
}
