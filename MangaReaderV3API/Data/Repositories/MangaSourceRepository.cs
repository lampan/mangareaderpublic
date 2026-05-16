using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Repositories
{
    public class MangaSourceRepository(AppDbContext context) : IMangaSourceRepository
    {
        public async Task<MangaSource?> GetSourceAsync(int mangaId, string sourceName)
        {
            return await context.MangaSources
                .SingleOrDefaultAsync(s => s.MangaId == mangaId && s.SourceName == sourceName);
        }

        public async Task<IEnumerable<MangaSourceDTO>> GetSourcesForMangaAsync(int mangaId)
        {
            return await context.MangaSources
                .Where(s => s.MangaId == mangaId)
                .OrderBy(s => s.SourceName)
                .Select(s => new MangaSourceDTO
                {
                    Id = s.Id,
                    SourceName = s.SourceName,
                    SourceId = s.SourceId,
                    SourceUrl = s.SourceUrl,
                    SyncStatus = s.SyncStatus.ToString(),
                    LastSyncAttempt = s.LastSyncAttempt,
                    SyncError = s.SyncError,
                    MetadataApplied = s.MetadataApplied
                })
                .ToListAsync();
        }

        public async Task<MangaSource> AddSourceAsync(int mangaId, string sourceName, string? sourceId = null, string? sourceUrl = null)
        {
            // Validate FK reference exists
            var mangaExists = await context.Mangas.AnyAsync(m => m.MangaId == mangaId);
            if (!mangaExists)
                throw new InvalidOperationException($"Manga with ID {mangaId} does not exist");

            // Check if source already exists
            var existing = await context.MangaSources
                .SingleOrDefaultAsync(s => s.MangaId == mangaId && s.SourceName == sourceName);

            if (existing != null)
            {
                // Update existing source
                existing.SourceId = sourceId ?? existing.SourceId;
                existing.SourceUrl = sourceUrl ?? existing.SourceUrl;
                existing.UpdatedAt = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
                return existing;
            }

            var source = new MangaSource
            {
                MangaId = mangaId,
                SourceName = sourceName,
                SourceId = sourceId,
                SourceUrl = sourceUrl,
                SyncStatus = SourceSyncStatus.NotAttempted,
                CreatedAt = DateTimeOffset.UtcNow
            };

            context.MangaSources.Add(source);
            await context.SaveChangesAsync();
            return source;
        }

        public async Task<MangaSource?> UpdateSyncStatusAsync(int sourceId, SourceSyncStatus status, string? error = null, bool metadataApplied = false)
        {
            var source = await context.MangaSources
                .SingleOrDefaultAsync(s => s.Id == sourceId);

            if (source == null) return null;

            source.SyncStatus = status;
            source.SyncError = error;
            source.MetadataApplied = metadataApplied;
            source.LastSyncAttempt = DateTimeOffset.UtcNow;
            source.UpdatedAt = DateTimeOffset.UtcNow;

            await context.SaveChangesAsync();
            return source;
        }

        public async Task<bool> DeleteSourceAsync(int sourceId)
        {
            var source = await context.MangaSources
                .SingleOrDefaultAsync(s => s.Id == sourceId);

            if (source == null) return false;

            context.MangaSources.Remove(source);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<IEnumerable<int>> GetMangaIdsWithoutSourceAsync(string sourceName, int limit = 100)
        {
            // Get manga IDs that don't have a source entry for the specified source name
            return await context.Mangas
                .Where(m => !context.MangaSources
                    .Any(s => s.MangaId == m.MangaId && s.SourceName == sourceName))
                .OrderBy(m => m.MangaId)
                .Take(limit)
                .Select(m => m.MangaId)
                .ToListAsync();
        }

        public async Task<IEnumerable<int>> GetMangaIdsWithFailedSyncAsync(string sourceName, int limit = 100)
        {
            // Get manga IDs that have a failed sync status for the specified source
            return await context.MangaSources
                .Where(s => s.SourceName == sourceName && s.SyncStatus == SourceSyncStatus.Failed)
                .OrderBy(s => s.LastSyncAttempt)
                .Take(limit)
                .Select(s => s.MangaId)
                .ToListAsync();
        }

        public async Task<int> ResetRateLimitedFailuresAsync(string sourceName)
        {
            var rateLimited = await context.MangaSources
                .Where(s => s.SourceName == sourceName
                    && s.SyncStatus == SourceSyncStatus.Failed
                    && s.SyncError != null
                    && s.SyncError.Contains("429"))
                .ToListAsync();

            context.MangaSources.RemoveRange(rateLimited);
            await context.SaveChangesAsync();
            return rateLimited.Count;
        }

        public async Task<HashSet<int>> GetMangaIdsWithTerminalStatusAsync(string sourceName)
        {
            var ids = await context.MangaSources
                .Where(s => s.SourceName == sourceName &&
                    (s.SyncStatus == SourceSyncStatus.Success ||
                     s.SyncStatus == SourceSyncStatus.Failed ||
                     s.SyncStatus == SourceSyncStatus.NotFound))
                .Select(s => s.MangaId)
                .ToListAsync();
            return [.. ids];
        }
    }
}
