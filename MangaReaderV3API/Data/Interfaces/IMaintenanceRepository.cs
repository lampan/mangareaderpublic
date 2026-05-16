using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Interfaces;

/// <summary>
/// Repository for maintenance operations including health checks, orphan cleanup, and category repair.
/// </summary>
public interface IMaintenanceRepository
{
    // === Summary ===

    /// <summary>
    /// Gets a summary of system health status.
    /// </summary>
    Task<MaintenanceSummaryDTO> GetMaintenanceSummaryAsync();

    // === Integrity Checking ===

    /// <summary>
    /// Gets a manga by its ID.
    /// </summary>
    Task<Manga?> GetMangaByIdAsync(int mangaId);

    /// <summary>
    /// Gets manga records where the source file doesn't exist on disk.
    /// </summary>
    Task<List<Manga>> GetMangaWithMissingFilesAsync(int limit = 100);

    /// <summary>
    /// Gets all manga in a specific directory.
    /// </summary>
    Task<List<Manga>> GetMangaByDirectoryAsync(string directoryPath);

    /// <summary>
    /// Gets a manga by its file path.
    /// </summary>
    Task<Manga?> GetMangaByFilePathAsync(string filePath);

    /// <summary>
    /// Gets a manga by its file hash.
    /// </summary>
    Task<Manga?> GetMangaByFileHashAsync(string fileHash);

    /// <summary>
    /// Finds a manga with the same hash but different path (move detection).
    /// </summary>
    Task<Manga?> FindMovedMangaAsync(string fileHash, string oldFilePath);

    /// <summary>
    /// Updates a manga's file path (for move detection).
    /// </summary>
    Task<bool> UpdateMangaFilePathAsync(int mangaId, string newFilePath);

    /// <summary>
    /// Deletes a manga and optionally its thumbnail.
    /// </summary>
    Task<int> DeleteMangaAsync(int mangaId, bool deleteThumbnail = true);

    // === Orphan Detection ===

    /// <summary>
    /// Finds manga records where the source file doesn't exist.
    /// </summary>
    Task<List<OrphanedMangaDTO>> FindOrphanedMangaAsync(int batchSize = 100);

    /// <summary>
    /// Deletes multiple orphaned manga records.
    /// </summary>
    Task<int> DeleteOrphanedMangaAsync(List<int> mangaIds);

    // === Category Maintenance ===

    /// <summary>
    /// Gets categories with zero manga.
    /// </summary>
    Task<List<CategoryDTO>> GetEmptyCategoriesAsync();

    /// <summary>
    /// Gets categories with invalid ParentCategoryId references.
    /// </summary>
    Task<List<CategoryDTO>> GetCategoriesWithBrokenParentAsync();

    /// <summary>
    /// Updates category timestamps based on the latest manga modification dates.
    /// </summary>
    Task<int> UpdateCategoryTimestampsFromMangaAsync();

    /// <summary>
    /// Sets ParentCategoryId to null for categories with invalid parent references.
    /// </summary>
    Task<int> FixBrokenCategoryParentsAsync();

    /// <summary>
    /// Deletes categories with zero manga.
    /// </summary>
    Task<int> DeleteEmptyCategoriesAsync();

    // === Thumbnail Health ===

    /// <summary>
    /// Gets manga where ThumbnailPath is null or the file doesn't exist.
    /// </summary>
    Task<List<Manga>> GetMangaWithMissingThumbnailsAsync(int limit = 100);

    /// <summary>
    /// Clears the ThumbnailPath for a manga (used when the thumbnail file no longer exists).
    /// </summary>
    Task ClearStaleThumbnailPathAsync(int mangaId);

    // === Bulk Operations ===

    /// <summary>
    /// Deletes multiple manga records.
    /// </summary>
    Task<int> BulkDeleteMangaAsync(List<int> mangaIds, bool deleteThumbnails = true);

    /// <summary>
    /// Deletes multiple categories.
    /// </summary>
    Task<int> BulkDeleteCategoriesAsync(List<int> categoryIds, bool moveMangaToRoot = true);

    // === Health Check ===

    /// <summary>
    /// Performs a comprehensive health check and returns all issues found.
    /// </summary>
    Task<HealthCheckResultDTO> RunHealthCheckAsync(string? directoryPath = null);

    /// <summary>
    /// Gets the total count of manga records.
    /// </summary>
    Task<int> GetTotalMangaCountAsync();

    /// <summary>
    /// Gets manga records for health checking in batches.
    /// </summary>
    Task<List<Manga>> GetMangaBatchForHealthCheckAsync(int skip, int take);

    // === Purge Operations ===

    /// <summary>
    /// Purges all thumbnails - deletes files from disk and clears DB paths.
    /// </summary>
    Task<PurgeResultDTO> PurgeAllThumbnailsAsync();

    /// <summary>
    /// Deletes thumbnail files on disk that are not referenced by any manga record.
    /// Keeps currently referenced thumbnails intact.
    /// </summary>
    Task<PurgeResultDTO> PruneOrphanThumbnailFilesAsync();

    /// <summary>
    /// Purges all manga records from the database. Does NOT delete files on disk.
    /// </summary>
    Task<PurgeResultDTO> PurgeAllMangaAsync();

    /// <summary>
    /// Purges all categories. Moves manga to root first.
    /// </summary>
    Task<PurgeResultDTO> PurgeAllCategoriesAsync();

    /// <summary>
    /// Purges job history records.
    /// </summary>
    /// <param name="olderThanDays">Only delete records older than this many days. Null = delete all.</param>
    Task<PurgeResultDTO> PurgeJobHistoryAsync(int? olderThanDays = null);

    /// <summary>
    /// Full database reset - purges everything.
    /// </summary>
    Task<FullResetResultDTO> FullDatabaseResetAsync();
}
