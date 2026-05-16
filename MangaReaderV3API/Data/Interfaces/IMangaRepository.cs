using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Interfaces
{
    public interface IMangaRepository
    {
        // Query operations (using DTOs)
        Task<MangaDTO?> GetByIdAsync(int id, bool includeNavigationProperties = false);
        Task<List<MangaDTO>> GetAllAsync(bool includeNavigationProperties = false);
        Task<List<MangaDTO>> GetByTagAsync(int tagId, bool includeNavigationProperties = false);
        Task<List<MangaDTO>> GetByAuthorAsync(int authorId, bool includeNavigationProperties = false);
        Task<List<MangaDTO>> GetBySeriesAsync(int seriesId, bool includeNavigationProperties = false);
        Task<(List<MangaDTO> Items, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, bool includeNavigationProperties = false);
        Task<bool> ExistsAsync(int id);
        Task<List<MangaDTO>> SearchAsync(string searchTerm, int pageNumber, int pageSize, bool includeNavigationProperties = false);
        Task<(List<MangaDTO> Items, int TotalCount)> AdvancedSearchAsync(AdvancedSearchRequest request);
        Task<List<MangaDTO>> SearchByFileHashAsync(string fileHash);
        Task<MangaDTO?> GetByFilePathAsync(string filePath);
        Task<Manga?> GetByFileHashAsync(string fileHash);
        Task<Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>> GetMangaMetadataMapAsync(string directoryPath);

        /// <summary>
        /// Efficiently checks if a manga exists by file hash or file path
        /// </summary>
        /// <param name="fileHash">The file hash to check</param>
        /// <param name="filePath">Optional file path to check</param>
        /// <param name="matchBoth">If true, requires both hash AND path to match. If false, matches if either hash OR path matches.</param>
        /// <returns>A tuple containing (exists, mangaId)</returns>
        Task<(bool exists, int? mangaId)> ExistsByHashOrPathAsync(string fileHash, string? filePath = null, bool matchBoth = false);

        /// <summary>
        /// Finds existing manga information by file hash or file path in a single optimized query.
        /// Returns all information needed to determine how to handle the file (skip, update, or create).
        /// </summary>
        /// <param name="fileHash">The file hash to check</param>
        /// <param name="filePath">The file path to check</param>
        /// <returns>MangaExistenceInfo if a match is found, null otherwise</returns>
        Task<MangaExistenceInfo?> FindExistingMangaInfoAsync(string fileHash, string filePath);

        // Category operations
        /// <summary>
        /// Gets or creates a category path hierarchy.
        /// E.g., ["Romance", "Fantasy"] creates "Romance" (parent) -> "Fantasy" (child).
        /// </summary>
        Task<Category> GetOrCreateCategoryPathAsync(IEnumerable<string> pathSegments);
        Task<List<MangaDTO>> GetByCategoryNameAsync(string categoryName, bool includeNavigationProperties = false);
        Task<List<MangaDTO>> GetByCategoryIdAsync(int categoryId, bool includeNavigationProperties = false);
        Task<List<CategoryDTO>> GetAllCategoriesAsync();

        /// <summary>
        /// Updates the LastModified timestamp for a category.
        /// Should be called when manga is added to or removed from the category.
        /// </summary>
        Task UpdateCategoryLastModifiedAsync(int categoryId);

        /// <summary>
        /// Searches categories by name with server-side filtering and sorting for large category lists.
        /// </summary>
        /// <param name="query">Search query to filter by name</param>
        /// <param name="limit">Maximum results to return</param>
        /// <param name="sortBy">Sort order: name_asc, name_desc, modified_desc, created_desc</param>
        Task<List<CategoryDTO>> SearchCategoriesAsync(string query, int limit = 100, string sortBy = "name_asc");

        /// <summary>
        /// Gets a paginated list of categories with server-side filtering and sorting.
        /// Designed for browsing thousands of categories with full pagination support.
        /// </summary>
        /// <param name="query">Optional search query to filter by name</param>
        /// <param name="page">Page number (1-based)</param>
        /// <param name="pageSize">Number of items per page</param>
        /// <param name="sortBy">Sort order: name_asc, name_desc, modified_desc, created_desc</param>
        /// <returns>Tuple of (categories list, total count)</returns>
        Task<(List<CategoryDTO> Categories, int TotalCount)> GetCategoriesPagedAsync(string? query, int page, int pageSize, string sortBy = "name_asc");

        /// <summary>
        /// Gets search suggestions for autocomplete based on a query string.
        /// Searches across tags, artists, authors, series, groups, characters, and parodies.
        /// </summary>
        /// <param name="query">The search query to match against entity names</param>
        /// <param name="limitPerType">Maximum number of suggestions per entity type (default: 5)</param>
        /// <returns>A list of search suggestions grouped by type</returns>
        Task<List<SearchSuggestionDTO>> GetSearchSuggestionsAsync(string query, int limitPerType = 5);

        // Entity lookup operations
        Task<Artist?> GetArtistByNameAsync(string name);
        Task<Author?> GetAuthorByNameAsync(string name);
        Task<Group?> GetGroupByNameAsync(string name);
        Task<Event?> GetEventByNameAsync(string name);
        Task<Series?> GetSeriesByNameAsync(string name);
        Task<Magazine?> GetMagazineByNameAsync(string name);

        // Command operations (using entities)
        Task<Manga> CreateAsync(Manga manga);
        Task UpdateAsync(Manga manga);

        /// <summary>
        /// Updates ONLY the thumbnail-related fields for a manga using raw SQL.
        /// This bypasses EF navigation property complexity that can cause update issues.
        /// </summary>
        Task<bool> UpdateThumbnailAsync(int mangaId, string? thumbnailPath, DateTimeOffset? thumbnailLastModified = null);

        Task DeleteAsync(int id);
        Task<Manga> UpdateMangaInfoAsync(int id, MangaInfo info);
        Task AddTagAsync(int mangaId, int tagId);
        Task RemoveTagAsync(int mangaId, int tagId);
        Task AddTagsAsync(int mangaId, IEnumerable<int> tagIds);
        /// <summary>
        /// Finds or creates tags by name and adds them to the manga. Never removes existing tags.
        /// Tag format: "prefix:name" (e.g. "female:glasses") or plain "name".
        /// </summary>
        Task AddTagsByNameAsync(int mangaId, IEnumerable<string> tagNames);
        Task RemoveTagsAsync(int mangaId, IEnumerable<int> tagIds);
        Task BulkUpdateRatingsAsync(IDictionary<int, int> mangaRatings);
        Task BulkUpdateStatusesAsync(IDictionary<int, string> mangaStatuses);
        Task UpdateSearchCountsAsync(IEnumerable<int> mangaIds);
        Task IncrementViewCountAsync(int id);
        Task IncrementSearchCountAsync(int id);

        // Rating operations
        Task<double> AddOrUpdateRatingAsync(int mangaId, string userId, int ratingValue);
        Task<int?> GetUserRatingAsync(int mangaId, string userId);

        // Bulk operations
        Task BulkCreateAsync(IEnumerable<(Manga Manga, MangaRelations Relations)> batch);
        Task BulkUpdateAsync(IEnumerable<Manga> mangas);
    }
}