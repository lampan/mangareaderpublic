using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MangaReaderV3API.Data.Repositories;

/// <summary>
/// Repository for maintenance operations including health checks, orphan cleanup, and category repair.
/// </summary>
public class MaintenanceRepository(
    IDatabaseQuery<Manga> dbQuery,
    ILogger<MaintenanceRepository> logger,
    IJobHistoryService jobHistoryService,
    IOptions<FileProcessingOptions> fileOptions) : IMaintenanceRepository
{
    private readonly string _thumbnailDirectory = fileOptions.Value.ThumbnailDirectory ?? "thumbnails";

    // === Summary ===

    public async Task<MaintenanceSummaryDTO> GetMaintenanceSummaryAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        var totalManga = await context.Mangas.CountAsync();
        var emptyCategories = await GetEmptyCategoriesCountAsync(context);
        var brokenParentCategories = await GetBrokenParentCategoriesCountAsync(context);

        // Get last health check and orphan cleanup from job history
        var lastHealthCheck = await context.JobHistory
            .Where(j => j.JobType == JobTypes.RunHealthCheck && j.Status == "Completed")
            .OrderByDescending(j => j.CompletedAt)
            .Select(j => j.CompletedAt)
            .FirstOrDefaultAsync();

        var lastOrphanCleanup = await context.JobHistory
            .Where(j => j.JobType == JobTypes.CleanOrphanedManga && j.Status == "Completed")
            .OrderByDescending(j => j.CompletedAt)
            .Select(j => j.CompletedAt)
            .FirstOrDefaultAsync();

        return new MaintenanceSummaryDTO
        {
            TotalManga = totalManga,
            MangaWithMissingFiles = 0, // Calculated during health check
            MangaWithMissingThumbnails = await GetMissingThumbnailsCountAsync(context),
            MangaWithCorruptArchives = 0, // Calculated during health check
            EmptyCategories = emptyCategories,
            CategoriesWithBrokenParent = brokenParentCategories,
            OrphanedRecords = 0, // Calculated during health check
            LastHealthCheck = lastHealthCheck.HasValue ? new DateTimeOffset(lastHealthCheck.Value, TimeSpan.Zero) : null,
            LastOrphanCleanup = lastOrphanCleanup.HasValue ? new DateTimeOffset(lastOrphanCleanup.Value, TimeSpan.Zero) : null
        };
    }

    private static async Task<int> GetEmptyCategoriesCountAsync(AppDbContext context)
    {
        return await context.Categories
            .Where(c => !context.Mangas.Any(m => m.CategoryId == c.CategoryId))
            .CountAsync();
    }

    private static async Task<int> GetBrokenParentCategoriesCountAsync(AppDbContext context)
    {
        return await context.Categories
            .Where(c => c.ParentCategoryId != null &&
                       !context.Categories.Any(p => p.CategoryId == c.ParentCategoryId))
            .CountAsync();
    }

    private async Task<int> GetMissingThumbnailsCountAsync(AppDbContext context)
    {
        // Fast query: only count manga with null thumbnails
        // File existence checks are expensive and done during health check instead
        return await context.Mangas.CountAsync(m => m.ThumbnailPath == null);
    }

    // === Integrity Checking ===

    public async Task<Manga?> GetMangaByIdAsync(int mangaId)
    {
        var context = await dbQuery.CreateContextAsync();
        return await context.Mangas.SingleOrDefaultAsync(m => m.MangaId == mangaId);
    }

    public async Task<List<Manga>> GetMangaWithMissingFilesAsync(int limit = 100)
    {
        var context = await dbQuery.CreateContextAsync();
        var allManga = await context.Mangas
            .Where(m => m.FilePath != null)
            .Take(limit * 10) // Get more to filter
            .ToListAsync();

        var missingFiles = new List<Manga>();
        foreach (var manga in allManga)
        {
            if (!File.Exists(manga.FilePath))
            {
                missingFiles.Add(manga);
                if (missingFiles.Count >= limit)
                    break;
            }
        }

        return missingFiles;
    }

    public async Task<List<Manga>> GetMangaByDirectoryAsync(string directoryPath)
    {
        var normalizedPath = Path.GetFullPath(directoryPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var context = await dbQuery.CreateContextAsync();

        return await context.Mangas
            .Where(m => m.FilePath != null && m.FilePath.StartsWith(normalizedPath))
            .ToListAsync();
    }

    public async Task<Manga?> GetMangaByFilePathAsync(string filePath)
    {
        var context = await dbQuery.CreateContextAsync();
        return await context.Mangas.SingleOrDefaultAsync(m => m.FilePath == filePath);
    }

    public async Task<Manga?> GetMangaByFileHashAsync(string fileHash)
    {
        var context = await dbQuery.CreateContextAsync();
        return await context.Mangas.FirstOrDefaultAsync(m => m.FileHash == fileHash);
    }

    public async Task<Manga?> FindMovedMangaAsync(string fileHash, string oldFilePath)
    {
        var context = await dbQuery.CreateContextAsync();
        return await context.Mangas
            .FirstOrDefaultAsync(m => m.FileHash == fileHash && m.FilePath != oldFilePath);
    }

    public async Task<bool> UpdateMangaFilePathAsync(int mangaId, string newFilePath)
    {
        var context = await dbQuery.CreateContextAsync();
        var manga = await context.Mangas.FindAsync(mangaId);

        if (manga == null)
            return false;

        var oldCategoryId = manga.CategoryId;

        manga.FilePath = newFilePath;
        manga.LastModified = DateTimeOffset.UtcNow;

        await context.SaveChangesAsync();

        // Update old category timestamp if it exists
        if (oldCategoryId.HasValue)
        {
            var oldCategory = await context.Categories.FindAsync(oldCategoryId.Value);
            if (oldCategory != null)
            {
                // Use reflection to set the LastModified since it's init-only
                var entry = context.Entry(oldCategory);
                entry.Property(nameof(Category.LastModified)).CurrentValue = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
            }
        }

        logger.LogInformation("Updated manga {MangaId} file path to {NewPath}", mangaId, newFilePath);
        return true;
    }

    public async Task<int> DeleteMangaAsync(int mangaId, bool deleteThumbnail = true)
    {
        var context = await dbQuery.CreateContextAsync();
        var manga = await context.Mangas
            .Include(m => m.MangaTags)
            .Include(m => m.MangaAuthors)
            .Include(m => m.MangaArtists)
            .Include(m => m.MangaSeries)
            .Include(m => m.MangaGroups)
            .Include(m => m.MangaCharacters)
            .Include(m => m.ChapterLinks)
            .Include(m => m.Sources)
            .Include(m => m.UserProgress)
            .SingleOrDefaultAsync(m => m.MangaId == mangaId);

        if (manga == null)
            return 0;

        var categoryId = manga.CategoryId;

        // Delete thumbnail file if requested
        if (deleteThumbnail && !string.IsNullOrEmpty(manga.ThumbnailPath))
        {
            var thumbnailPath = Path.Combine(_thumbnailDirectory, manga.ThumbnailPath);
            if (File.Exists(thumbnailPath))
            {
                try
                {
                    File.Delete(thumbnailPath);
                    logger.LogDebug("Deleted thumbnail {ThumbnailPath}", thumbnailPath);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to delete thumbnail {ThumbnailPath}", thumbnailPath);
                }
            }
        }

        // Remove related entities
        if (manga.MangaTags?.Any() == true)
            context.MangaTags.RemoveRange(manga.MangaTags);
        if (manga.MangaAuthors?.Any() == true)
            context.MangaAuthors.RemoveRange(manga.MangaAuthors);
        if (manga.MangaArtists?.Any() == true)
            context.MangaArtists.RemoveRange(manga.MangaArtists);
        if (manga.MangaSeries?.Any() == true)
            context.MangaSeries.RemoveRange(manga.MangaSeries);
        if (manga.MangaGroups?.Any() == true)
            context.MangaGroups.RemoveRange(manga.MangaGroups);
        if (manga.MangaCharacters?.Any() == true)
            context.MangaCharacters.RemoveRange(manga.MangaCharacters);
        if (manga.ChapterLinks?.Any() == true)
            context.MangaChapterLinks.RemoveRange(manga.ChapterLinks);
        if (manga.Sources?.Any() == true)
            context.MangaSources.RemoveRange(manga.Sources);
        if (manga.UserProgress?.Any() == true)
            context.UserReadingProgress.RemoveRange(manga.UserProgress);

        // Delete favorites for this manga
        var favorites = await context.Favorites.Where(f => f.MangaId == mangaId).ToListAsync();
        if (favorites.Any())
            context.Favorites.RemoveRange(favorites);

        // Delete reading sessions
        var sessions = await context.UserReadingSessions.Where(s => s.MangaId == mangaId).ToListAsync();
        if (sessions.Any())
            context.UserReadingSessions.RemoveRange(sessions);

        context.Mangas.Remove(manga);
        var result = await context.SaveChangesAsync();

        // Update category timestamp
        if (categoryId.HasValue)
        {
            var category = await context.Categories.FindAsync(categoryId.Value);
            if (category != null)
            {
                var entry = context.Entry(category);
                entry.Property(nameof(Category.LastModified)).CurrentValue = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
            }
        }

        logger.LogInformation("Deleted manga {MangaId} (Title: {Title})", mangaId, manga.Title);
        return result > 0 ? 1 : 0;
    }

    // === Orphan Detection ===

    public async Task<List<OrphanedMangaDTO>> FindOrphanedMangaAsync(int batchSize = 100)
    {
        var context = await dbQuery.CreateContextAsync();
        var orphans = new List<OrphanedMangaDTO>();

        // Process in batches to avoid loading entire DB into memory
        const int processingBatchSize = 500;
        var skip = 0;

        while (orphans.Count < batchSize)
        {
            var mangaBatch = await context.Mangas
                .Include(m => m.Category)
                .Where(m => m.FilePath != null)
                .OrderBy(m => m.MangaId)
                .Skip(skip)
                .Take(processingBatchSize)
                .ToListAsync();

            if (mangaBatch.Count == 0)
                break; // No more manga to check

            // Check file existence in parallel for better performance
            var checkTasks = mangaBatch.Select(manga => Task.Run(() => new
            {
                Manga = manga,
                Exists = File.Exists(manga.FilePath)
            })).ToList();

            var results = await Task.WhenAll(checkTasks);

            foreach (var result in results.Where(r => !r.Exists))
            {
                orphans.Add(new OrphanedMangaDTO
                {
                    MangaId = result.Manga.MangaId,
                    Title = result.Manga.Title ?? "Unknown",
                    FilePath = result.Manga.FilePath ?? "",
                    ThumbnailPath = result.Manga.ThumbnailPath,
                    DateAdded = result.Manga.DateAdded,
                    CategoryName = result.Manga.Category?.CategoryName
                });

                if (orphans.Count >= batchSize)
                    break;
            }

            skip += processingBatchSize;
        }

        return orphans;
    }

    public async Task<int> DeleteOrphanedMangaAsync(List<int> mangaIds)
    {
        var deletedCount = 0;
        foreach (var mangaId in mangaIds)
        {
            deletedCount += await DeleteMangaAsync(mangaId, deleteThumbnail: true);
        }
        return deletedCount;
    }

    // === Category Maintenance ===

    public async Task<List<CategoryDTO>> GetEmptyCategoriesAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        return await context.Categories
            .Where(c => !context.Mangas.Any(m => m.CategoryId == c.CategoryId))
            .Select(c => new CategoryDTO
            {
                CategoryId = c.CategoryId,
                CategoryName = c.CategoryName ?? "",
                ParentCategoryId = c.ParentCategoryId,
                CreatedAt = c.CreatedAt,
                LastModified = c.LastModified
            })
            .ToListAsync();
    }

    public async Task<List<CategoryDTO>> GetCategoriesWithBrokenParentAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        var validCategoryIds = await context.Categories.Select(c => c.CategoryId).ToListAsync();

        return await context.Categories
            .Where(c => c.ParentCategoryId != null && !validCategoryIds.Contains(c.ParentCategoryId.Value))
            .Select(c => new CategoryDTO
            {
                CategoryId = c.CategoryId,
                CategoryName = c.CategoryName ?? "",
                ParentCategoryId = c.ParentCategoryId,
                CreatedAt = c.CreatedAt,
                LastModified = c.LastModified
            })
            .ToListAsync();
    }

    public async Task<int> UpdateCategoryTimestampsFromMangaAsync()
    {
        var context = await dbQuery.CreateContextAsync();
        var updatedCount = 0;

        var categories = await context.Categories.ToListAsync();

        foreach (var category in categories)
        {
            var latestMangaDate = await context.Mangas
                .Where(m => m.CategoryId == category.CategoryId)
                .MaxAsync(m => (DateTimeOffset?)m.LastModified);

            if (latestMangaDate.HasValue && latestMangaDate.Value > category.LastModified)
            {
                var entry = context.Entry(category);
                entry.Property(nameof(Category.LastModified)).CurrentValue = latestMangaDate.Value;
                updatedCount++;
            }
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Updated timestamps for {Count} categories", updatedCount);
        return updatedCount;
    }

    public async Task<int> FixBrokenCategoryParentsAsync()
    {
        var context = await dbQuery.CreateContextAsync();
        var validCategoryIds = await context.Categories.Select(c => c.CategoryId).ToListAsync();

        var brokenCategories = await context.Categories
            .Where(c => c.ParentCategoryId != null && !validCategoryIds.Contains(c.ParentCategoryId.Value))
            .ToListAsync();

        foreach (var category in brokenCategories)
        {
            var entry = context.Entry(category);
            entry.Property(nameof(Category.ParentCategoryId)).CurrentValue = null;
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Fixed {Count} categories with broken parent references", brokenCategories.Count);
        return brokenCategories.Count;
    }

    public async Task<int> DeleteEmptyCategoriesAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        var emptyCategories = await context.Categories
            .Where(c => !context.Mangas.Any(m => m.CategoryId == c.CategoryId))
            .ToListAsync();

        // Don't delete categories that have subcategories
        var categoriesWithChildren = await context.Categories
            .Where(c => c.ParentCategoryId != null)
            .Select(c => c.ParentCategoryId!.Value)
            .Distinct()
            .ToListAsync();

        var categoriesToDelete = emptyCategories
            .Where(c => !categoriesWithChildren.Contains(c.CategoryId))
            .ToList();

        context.Categories.RemoveRange(categoriesToDelete);
        await context.SaveChangesAsync();

        logger.LogInformation("Deleted {Count} empty categories", categoriesToDelete.Count);
        return categoriesToDelete.Count;
    }

    // === Thumbnail Health ===

    public async Task<List<Manga>> GetMangaWithMissingThumbnailsAsync(int limit = 100)
    {
        var context = await dbQuery.CreateContextAsync();
        var missingThumbnails = new List<Manga>();

        // First, get manga with null thumbnails
        var nullThumbnails = await context.Mangas
            .Where(m => m.ThumbnailPath == null)
            .Take(limit)
            .ToListAsync();

        missingThumbnails.AddRange(nullThumbnails);

        if (missingThumbnails.Count >= limit)
            return missingThumbnails.Take(limit).ToList();

        // Then check for manga with non-existent thumbnail files
        var mangaWithThumbnails = await context.Mangas
            .Where(m => m.ThumbnailPath != null)
            .Take(limit * 5)
            .ToListAsync();

        foreach (var manga in mangaWithThumbnails)
        {
            var fullPath = Path.Combine(_thumbnailDirectory, manga.ThumbnailPath!);
            if (!File.Exists(fullPath))
            {
                missingThumbnails.Add(manga);
                if (missingThumbnails.Count >= limit)
                    break;
            }
        }

        return missingThumbnails.Take(limit).ToList();
    }

    public async Task ClearStaleThumbnailPathAsync(int mangaId)
    {
        var context = await dbQuery.CreateContextAsync();
        var manga = await context.Mangas.FindAsync(mangaId);

        if (manga == null)
            return;

        manga.ThumbnailPath = null;
        manga.ThumbnailLastModified = null;

        await context.SaveChangesAsync();
        logger.LogDebug("Cleared stale thumbnail path for manga {MangaId}", mangaId);
    }

    // === Bulk Operations ===

    public async Task<int> BulkDeleteMangaAsync(List<int> mangaIds, bool deleteThumbnails = true)
    {
        var deletedCount = 0;
        foreach (var mangaId in mangaIds)
        {
            try
            {
                deletedCount += await DeleteMangaAsync(mangaId, deleteThumbnails);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to delete manga {MangaId}", mangaId);
            }
        }
        return deletedCount;
    }

    public async Task<int> BulkDeleteCategoriesAsync(List<int> categoryIds, bool moveMangaToRoot = true)
    {
        var context = await dbQuery.CreateContextAsync();
        var deletedCount = 0;

        foreach (var categoryId in categoryIds)
        {
            var category = await context.Categories.FindAsync(categoryId);
            if (category == null)
                continue;

            if (moveMangaToRoot)
            {
                // Move manga to root (null category)
                var mangaInCategory = await context.Mangas
                    .Where(m => m.CategoryId == categoryId)
                    .ToListAsync();

                foreach (var manga in mangaInCategory)
                {
                    manga.CategoryId = null;
                }
            }
            else
            {
                // Delete manga in category
                var mangaInCategory = await context.Mangas
                    .Where(m => m.CategoryId == categoryId)
                    .Select(m => m.MangaId)
                    .ToListAsync();

                await BulkDeleteMangaAsync(mangaInCategory, deleteThumbnails: true);
            }

            // Update subcategories to have null parent
            var subcategories = await context.Categories
                .Where(c => c.ParentCategoryId == categoryId)
                .ToListAsync();

            foreach (var subcategory in subcategories)
            {
                var entry = context.Entry(subcategory);
                entry.Property(nameof(Category.ParentCategoryId)).CurrentValue = null;
            }

            context.Categories.Remove(category);
            deletedCount++;
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Deleted {Count} categories", deletedCount);
        return deletedCount;
    }

    // === Health Check ===

    public async Task<HealthCheckResultDTO> RunHealthCheckAsync(string? directoryPath = null)
    {
        var result = new HealthCheckResultDTO
        {
            Timestamp = DateTimeOffset.UtcNow,
            Issues = []
        };

        var context = await dbQuery.CreateContextAsync();

        // Get manga to check
        IQueryable<Manga> mangaQuery = context.Mangas.Include(m => m.Category);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            var normalizedPath = Path.GetFullPath(directoryPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            mangaQuery = mangaQuery.Where(m => m.FilePath != null && m.FilePath.StartsWith(normalizedPath));
        }

        var mangaList = await mangaQuery.ToListAsync();
        result.TotalChecked = mangaList.Count;

        // Check each manga
        foreach (var manga in mangaList)
        {
            var issues = await CheckMangaHealthAsync(manga);
            result.Issues.AddRange(issues);
        }

        // Check categories
        var categoryIssues = await CheckCategoryHealthAsync(context);
        result.Issues.AddRange(categoryIssues);

        result.IssueCount = result.Issues.Count;
        result.HealthyCount = result.TotalChecked - result.Issues.Count(i => i.MangaId != null);

        return result;
    }

    private async Task<List<HealthIssueDTO>> CheckMangaHealthAsync(Manga manga)
    {
        var issues = new List<HealthIssueDTO>();

        // Check for missing file
        if (!string.IsNullOrEmpty(manga.FilePath) && !File.Exists(manga.FilePath))
        {
            issues.Add(new HealthIssueDTO
            {
                MangaId = manga.MangaId,
                Title = manga.Title ?? "Unknown",
                FilePath = manga.FilePath,
                IssueType = HealthIssueTypes.MissingFile,
                Details = "Source file not found on disk",
                CanAutoRepair = true,
                SuggestedAction = RepairActions.DeleteFromDB
            });
        }

        // Check for missing thumbnail
        if (string.IsNullOrEmpty(manga.ThumbnailPath))
        {
            issues.Add(new HealthIssueDTO
            {
                MangaId = manga.MangaId,
                Title = manga.Title ?? "Unknown",
                FilePath = manga.FilePath ?? "",
                IssueType = HealthIssueTypes.MissingThumbnail,
                Details = "No thumbnail path set",
                CanAutoRepair = true,
                SuggestedAction = RepairActions.RegenerateThumbnail
            });
        }
        else
        {
            var thumbnailFullPath = Path.Combine(_thumbnailDirectory, manga.ThumbnailPath);
            if (!File.Exists(thumbnailFullPath))
            {
                issues.Add(new HealthIssueDTO
                {
                    MangaId = manga.MangaId,
                    Title = manga.Title ?? "Unknown",
                    FilePath = manga.FilePath ?? "",
                    IssueType = HealthIssueTypes.MissingThumbnail,
                    Details = $"Thumbnail file not found: {thumbnailFullPath}",
                    CanAutoRepair = true,
                    SuggestedAction = RepairActions.RegenerateThumbnail
                });
            }
        }

        return await Task.FromResult(issues);
    }

    private async Task<List<HealthIssueDTO>> CheckCategoryHealthAsync(AppDbContext context)
    {
        var issues = new List<HealthIssueDTO>();

        // Check for empty categories
        var emptyCategories = await context.Categories
            .Where(c => !context.Mangas.Any(m => m.CategoryId == c.CategoryId))
            .ToListAsync();

        foreach (var category in emptyCategories)
        {
            // Don't flag as issue if it has subcategories
            var hasSubcategories = await context.Categories.AnyAsync(c => c.ParentCategoryId == category.CategoryId);
            if (!hasSubcategories)
            {
                issues.Add(new HealthIssueDTO
                {
                    CategoryId = category.CategoryId,
                    Title = category.CategoryName ?? "Unknown",
                    IssueType = HealthIssueTypes.EmptyCategory,
                    Details = "Category has no manga",
                    CanAutoRepair = true,
                    SuggestedAction = RepairActions.RemoveCategory
                });
            }
        }

        // Check for broken parent references
        var validCategoryIds = await context.Categories.Select(c => c.CategoryId).ToListAsync();
        var brokenParents = await context.Categories
            .Where(c => c.ParentCategoryId != null && !validCategoryIds.Contains(c.ParentCategoryId.Value))
            .ToListAsync();

        foreach (var category in brokenParents)
        {
            issues.Add(new HealthIssueDTO
            {
                CategoryId = category.CategoryId,
                Title = category.CategoryName ?? "Unknown",
                IssueType = HealthIssueTypes.BrokenParent,
                Details = $"Parent category ID {category.ParentCategoryId} does not exist",
                CanAutoRepair = true,
                SuggestedAction = RepairActions.FixParentReference
            });
        }

        return issues;
    }

    public async Task<int> GetTotalMangaCountAsync()
    {
        return await dbQuery.CountAsync();
    }

    public async Task<List<Manga>> GetMangaBatchForHealthCheckAsync(int skip, int take)
    {
        var query = await dbQuery.QueryAsync();
        return await query
            .Include(m => m.Category)
            .OrderBy(m => m.MangaId)
            .Skip(skip)
            .Take(take)
            .ToListAsync();
    }

    // === Purge Operations ===

    public async Task<PurgeResultDTO> PurgeAllThumbnailsAsync()
    {
        var context = await dbQuery.CreateContextAsync();
        var filesDeleted = 0;

        // Delete all files in thumbnail directory
        if (Directory.Exists(_thumbnailDirectory))
        {
            try
            {
                var files = Directory.GetFiles(_thumbnailDirectory, "*", SearchOption.AllDirectories);
                foreach (var file in files)
                {
                    try
                    {
                        File.Delete(file);
                        filesDeleted++;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Failed to delete thumbnail file {File}", file);
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to enumerate thumbnail directory");
            }
        }

        // Clear all thumbnail paths in database
        var recordsAffected = await context.Mangas
            .Where(m => m.ThumbnailPath != null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.ThumbnailPath, (string?)null)
                .SetProperty(m => m.ThumbnailLastModified, (DateTimeOffset?)null));

        logger.LogWarning("PURGE THUMBNAILS: Deleted {Files} files, cleared {Records} DB paths",
            filesDeleted, recordsAffected);

        return new PurgeResultDTO
        {
            FilesDeleted = filesDeleted,
            RecordsAffected = recordsAffected,
            Message = $"Deleted {filesDeleted} thumbnail files and cleared {recordsAffected} database paths"
        };
    }

    public async Task<PurgeResultDTO> PruneOrphanThumbnailFilesAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        if (!Directory.Exists(_thumbnailDirectory))
        {
            return new PurgeResultDTO
            {
                FilesDeleted = 0,
                RecordsAffected = 0,
                Message = $"Thumbnail directory does not exist: {_thumbnailDirectory}"
            };
        }

        static string NormalizeFullPath(string path)
        {
            return Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        static bool IsPathWithinRoot(string candidate, string root, string rootWithSeparator)
        {
            return candidate.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                   candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
        }

        var normalizedRoot = NormalizeFullPath(_thumbnailDirectory);
        var rootWithSeparator = normalizedRoot + Path.DirectorySeparatorChar;

        var referencedPaths = await context.Mangas
            .Where(m => m.ThumbnailPath != null)
            .Select(m => m.ThumbnailPath!)
            .AsNoTracking()
            .ToListAsync();

        var referencedFullPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var storedPath in referencedPaths)
        {
            var fullPath = Path.IsPathRooted(storedPath)
                ? storedPath
                : Path.Combine(_thumbnailDirectory, storedPath);

            var normalizedReferencedPath = NormalizeFullPath(fullPath);

            // Defense-in-depth: ignore invalid/out-of-root DB references for prune keep-set.
            if (!IsPathWithinRoot(normalizedReferencedPath, normalizedRoot, rootWithSeparator))
            {
                logger.LogWarning(
                    "Skipping out-of-root thumbnail reference while pruning: {ThumbnailPath}",
                    storedPath);
                continue;
            }

            referencedFullPaths.Add(normalizedReferencedPath);
        }

        var filesDeleted = 0;
        var filesScanned = 0;
        var filesFailed = 0;

        // Depth-first traversal that explicitly skips reparse points (symlinks/junctions).
        var directoriesToVisit = new Stack<string>();
        var visitedDirectories = new List<string>();
        directoriesToVisit.Push(normalizedRoot);

        while (directoriesToVisit.Count > 0)
        {
            var currentDirectory = directoriesToVisit.Pop();

            IEnumerable<string> childDirectories;
            try
            {
                childDirectories = Directory.EnumerateDirectories(currentDirectory, "*", SearchOption.TopDirectoryOnly);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to enumerate subdirectories under {Directory}", currentDirectory);
                continue;
            }

            foreach (var childDirectory in childDirectories)
            {
                var normalizedChildDirectory = NormalizeFullPath(childDirectory);

                if (!IsPathWithinRoot(normalizedChildDirectory, normalizedRoot, rootWithSeparator))
                {
                    logger.LogWarning("Skipping out-of-root directory while pruning: {Directory}", childDirectory);
                    continue;
                }

                try
                {
                    var attributes = File.GetAttributes(childDirectory);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        logger.LogInformation("Skipping reparse-point directory during prune: {Directory}", childDirectory);
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to inspect directory attributes for {Directory}", childDirectory);
                    continue;
                }

                directoriesToVisit.Push(normalizedChildDirectory);
                visitedDirectories.Add(normalizedChildDirectory);
            }

            IEnumerable<string> filesInDirectory;
            try
            {
                filesInDirectory = Directory.EnumerateFiles(currentDirectory, "*", SearchOption.TopDirectoryOnly);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to enumerate files under {Directory}", currentDirectory);
                continue;
            }

            foreach (var file in filesInDirectory)
            {
                filesScanned++;
                var normalizedFile = NormalizeFullPath(file);

                if (!IsPathWithinRoot(normalizedFile, normalizedRoot, rootWithSeparator))
                {
                    logger.LogWarning("Skipping out-of-root file while pruning: {File}", file);
                    continue;
                }

                if (referencedFullPaths.Contains(normalizedFile))
                {
                    continue;
                }

                try
                {
                    File.Delete(file);
                    filesDeleted++;
                }
                catch (Exception ex)
                {
                    filesFailed++;
                    logger.LogWarning(ex, "Failed to delete orphan thumbnail file {File}", file);
                }
            }
        }

        // Clean up empty directories after orphan file deletion (deepest first), excluding reparse points.
        foreach (var dir in visitedDirectories.OrderByDescending(d => d.Length))
        {
            try
            {
                var attributes = File.GetAttributes(dir);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir);
                }
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to delete empty thumbnail directory {Directory}", dir);
            }
        }

        logger.LogInformation(
            "PRUNE ORPHAN THUMBNAILS: scanned={Scanned}, deleted={Deleted}, failed={Failed}, referenced={Referenced}",
            filesScanned, filesDeleted, filesFailed, referencedFullPaths.Count);

        return new PurgeResultDTO
        {
            FilesDeleted = filesDeleted,
            RecordsAffected = 0,
            Message = $"Scanned {filesScanned} files, deleted {filesDeleted} orphan thumbnails, {filesFailed} failed"
        };
    }

    public async Task<PurgeResultDTO> PurgeAllMangaAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        // Delete all related entities first (in correct order for FK constraints)
        // User-related
        await context.UserReadingSessions.ExecuteDeleteAsync();
        await context.UserReadingProgress.ExecuteDeleteAsync();
        await context.Favorites.ExecuteDeleteAsync();
        await context.UserMangaRatings.ExecuteDeleteAsync();

        // Chapter/source tracking
        await context.MangaChapterLinks.ExecuteDeleteAsync();
        await context.MangaSources.ExecuteDeleteAsync();
        await context.MangaPages.ExecuteDeleteAsync();

        // Many-to-many relationships
        await context.MangaTags.ExecuteDeleteAsync();
        await context.MangaAuthors.ExecuteDeleteAsync();
        await context.MangaArtists.ExecuteDeleteAsync();
        await context.MangaSeries.ExecuteDeleteAsync();
        await context.MangaGroups.ExecuteDeleteAsync();
        await context.MangaCharacters.ExecuteDeleteAsync();
        await context.MangaEvents.ExecuteDeleteAsync();
        await context.MangaMagazines.ExecuteDeleteAsync();

        // Delete all manga
        var deleted = await context.Mangas.ExecuteDeleteAsync();

        logger.LogWarning("PURGE MANGA: Deleted {Count} manga records", deleted);

        return new PurgeResultDTO
        {
            RecordsAffected = deleted,
            Message = $"Deleted {deleted} manga records from database"
        };
    }

    public async Task<PurgeResultDTO> PurgeAllCategoriesAsync()
    {
        var context = await dbQuery.CreateContextAsync();

        // Move all manga to root first
        await context.Mangas
            .Where(m => m.CategoryId != null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.CategoryId, (int?)null));

        // Delete all categories
        var deleted = await context.Categories.ExecuteDeleteAsync();

        logger.LogWarning("PURGE CATEGORIES: Deleted {Count} categories", deleted);

        return new PurgeResultDTO
        {
            RecordsAffected = deleted,
            Message = $"Deleted {deleted} categories"
        };
    }

    public async Task<PurgeResultDTO> PurgeJobHistoryAsync(int? olderThanDays = null)
    {
        var context = await dbQuery.CreateContextAsync();
        int deleted;

        if (olderThanDays.HasValue)
        {
            var cutoff = DateTime.UtcNow.AddDays(-olderThanDays.Value);
            deleted = await context.JobHistory
                .Where(j => j.StartedAt < cutoff)
                .ExecuteDeleteAsync();
        }
        else
        {
            deleted = await context.JobHistory.ExecuteDeleteAsync();
        }

        logger.LogWarning("PURGE JOB HISTORY: Deleted {Count} records", deleted);

        return new PurgeResultDTO
        {
            RecordsAffected = deleted,
            Message = olderThanDays.HasValue
                ? $"Deleted {deleted} job history records older than {olderThanDays} days"
                : $"Deleted {deleted} job history records"
        };
    }

    public async Task<FullResetResultDTO> FullDatabaseResetAsync()
    {
        var context = await dbQuery.CreateContextAsync();
        var result = new FullResetResultDTO();

        // 1. Purge thumbnails (files + DB)
        var thumbnailResult = await PurgeAllThumbnailsAsync();
        result.ThumbnailsDeleted = thumbnailResult.FilesDeleted;

        // 2. Delete reading sessions and progress
        result.ReadingProgressDeleted = await context.UserReadingSessions.ExecuteDeleteAsync();
        result.ReadingProgressDeleted += await context.UserReadingProgress.ExecuteDeleteAsync();

        // 3. Delete favorites
        result.FavoritesDeleted = await context.Favorites.ExecuteDeleteAsync();

        // 4. Purge manga (includes all relationships)
        var mangaResult = await PurgeAllMangaAsync();
        result.MangaDeleted = mangaResult.RecordsAffected;

        // 5. Purge categories
        var categoryResult = await PurgeAllCategoriesAsync();
        result.CategoriesDeleted = categoryResult.RecordsAffected;

        // 6. Purge job history
        var jobHistoryResult = await PurgeJobHistoryAsync();
        result.JobHistoryDeleted = jobHistoryResult.RecordsAffected;

        // 7. Also clear pending jobs
        await context.PendingJobs.ExecuteDeleteAsync();

        // 8. Clear chapter groups
        await context.MangaChapterGroups.ExecuteDeleteAsync();

        result.Message = "Full database reset completed";

        logger.LogWarning("FULL RESET: Manga={Manga}, Categories={Categories}, Thumbnails={Thumbnails}, " +
            "Favorites={Favorites}, ReadingProgress={Progress}, JobHistory={JobHistory}",
            result.MangaDeleted, result.CategoriesDeleted, result.ThumbnailsDeleted,
            result.FavoritesDeleted, result.ReadingProgressDeleted, result.JobHistoryDeleted);

        return result;
    }
}

/// <summary>
/// Options for file processing paths.
/// </summary>
public class FileProcessingOptions
{
    public string? ThumbnailDirectory { get; set; }
    public string? MangaFolderDirectory { get; set; }
}
