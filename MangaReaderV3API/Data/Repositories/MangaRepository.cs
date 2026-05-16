using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Hangfire;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services.Interfaces;
using ISystemConfigService = MangaReaderAPI.Services.Interfaces.ISystemConfigService;
using MangaReaderAPI.Services.Search;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MangaReaderV3API.Data.Repositories
{
    public class MangaRepository : IMangaRepository
    {
        private readonly IDatabaseQuery<Manga> _dbQuery;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ICacheService _cacheService;
        private readonly IMangaRelationshipHandler _relationshipHandler;
        private readonly IBackgroundJobClient _backgroundJobClient;
        private readonly ISystemConfigService? _configService;

        // Cache TTL properties (dynamic from config, falling back to defaults)
        private TimeSpan DefaultCacheTTL => TimeSpan.FromMinutes(_configService?.GetValue("Cache.DefaultTTLMinutes", 5) ?? 5);
        private TimeSpan LongCacheTTL => TimeSpan.FromMinutes(_configService?.GetValue("Cache.LongTTLMinutes", 60) ?? 60);
        private TimeSpan ShortCacheTTL => TimeSpan.FromMinutes(_configService?.GetValue("Cache.ShortTTLMinutes", 1) ?? 1);

        // Cache key prefixes for consistent naming
        private const string MANGA_ID_PREFIX = "manga:id:";
        private const string MANGA_ID_DETAILS_PREFIX = "manga:id:details:";
        private const string MANGA_ALL_PREFIX = "manga:all";
        private const string MANGA_ALL_DETAILS_PREFIX = "manga:all:details";
        private const string MANGA_TAG_PREFIX = "manga:tag:";
        private const string MANGA_TAG_DETAILS_PREFIX = "manga:tag:details:";
        private const string MANGA_AUTHOR_PREFIX = "manga:author:";
        private const string MANGA_AUTHOR_DETAILS_PREFIX = "manga:author:details:";
        private const string MANGA_SERIES_PREFIX = "manga:series:";
        private const string MANGA_SERIES_DETAILS_PREFIX = "manga:series:details:";
        private const string MANGA_CATEGORY_NAME_PREFIX = "manga:category:name:";
        private const string MANGA_CATEGORY_ID_PREFIX = "manga:category:id:";
        private const string MANGA_SEARCH_PREFIX = "manga:search:";
        private const string MANGA_FILEHASH_PREFIX = "manga:filehash:";

        // Batch size for bulk operations
        private const int DefaultBatchSize = 100;

        /// <summary>
        /// Static semaphore for category creation to prevent race conditions during parallel
        /// processing of the same category structure. Intentionally long-lived as a static
        /// field to coordinate across all repository instances.
        /// </summary>
        private static readonly SemaphoreSlim _categoryCreationLock = new(1, 1);

        public MangaRepository(
            IDatabaseQuery<Manga> dbQuery,
            ILogger<MangaRepository> logger,
            ICacheService cacheService,
            IMangaRelationshipHandler relationshipHandler,
            IBackgroundJobClient backgroundJobClient,
            ISystemConfigService? configService = null)
        {
            _dbQuery = dbQuery;
            _logger = logger;
            _cacheService = cacheService;
            _relationshipHandler = relationshipHandler;
            _backgroundJobClient = backgroundJobClient;
            _configService = configService;
        }

        #region Query Operations

        public async Task<Category> GetOrCreateCategoryPathAsync(IEnumerable<string> pathSegments)
        {
            var segments = pathSegments.ToList();
            if (segments.Count == 0)
                throw new ArgumentException("Path segments cannot be empty", nameof(pathSegments));

            // Use a static semaphore to prevent race conditions during parallel processing of the same category structure
            await _categoryCreationLock.WaitAsync();
            try
            {
                var context = await _dbQuery.CreateContextAsync();
                int? currentParentId = null;
                Category currentCategory = null!;

                foreach (var segment in segments)
                {
                    var category = await context.Categories
                        .SingleOrDefaultAsync(c => c.CategoryName == segment && c.ParentCategoryId == currentParentId);

                    if (category == null)
                    {
                        category = new Category
                        {
                            CategoryName = segment,
                            ParentCategoryId = currentParentId
                        };
                        context.Categories.Add(category);
                        await context.SaveChangesAsync();
                        await _cacheService.InvalidateCachePatternAsync("all_categories");
                        _logger.LogInformation("Created new category '{Name}' with ParentId {ParentId} -> ID: {CategoryId}",
                            segment, currentParentId, category.CategoryId);
                    }

                    currentCategory = category;
                    currentParentId = category.CategoryId;
                }

                return currentCategory;
            }
            finally
            {
                _categoryCreationLock.Release();
            }
        }

        public async Task<List<MangaDTO>> GetByCategoryNameAsync(string categoryName, bool includeNavigationProperties = false)
        {
            var cacheKey = $"{MANGA_CATEGORY_NAME_PREFIX}{categoryName}_{includeNavigationProperties}";
            var cached = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);
            if (cached != null) return cached;

            using var context = await _dbQuery.CreateContextAsync();

            // Get all category IDs with this name (could be under different parents)
            var categoryIds = await context.Categories
                .Where(c => c.CategoryName == categoryName)
                .Select(c => c.CategoryId)
                .ToListAsync();

            if (categoryIds.Count == 0) return new List<MangaDTO>();

            // Expand to include all sub-category IDs
            var allCategoryIds = await GetAllCategoryIdsInHierarchyAsync(categoryIds);

            var query = context.Mangas.AsNoTracking().Where(m => m.CategoryId.HasValue && allCategoryIds.Contains(m.CategoryId.Value));
            if (includeNavigationProperties) query = IncludeAllNavigationProperties(query);
            else query = IncludeNavigationProperties(query);

            var result = await MappedMangaDTO(query);
            await _cacheService.AddToCacheAsync(cacheKey, result, DefaultCacheTTL);
            return result;
        }

        public async Task<List<MangaDTO>> GetByCategoryIdAsync(int categoryId, bool includeNavigationProperties = false)
        {
            var cacheKey = $"{MANGA_CATEGORY_ID_PREFIX}{categoryId}_{includeNavigationProperties}";
            var cached = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);
            if (cached != null) return cached;

            using var context = await _dbQuery.CreateContextAsync();

            // Expand to include all sub-category IDs
            var allCategoryIds = await GetAllCategoryIdsInHierarchyAsync(new[] { categoryId });

            var query = context.Mangas.AsNoTracking().Where(m => m.CategoryId.HasValue && allCategoryIds.Contains(m.CategoryId.Value));
            if (includeNavigationProperties) query = IncludeAllNavigationProperties(query);
            else query = IncludeNavigationProperties(query);

            var result = await MappedMangaDTO(query);
            await _cacheService.AddToCacheAsync(cacheKey, result, DefaultCacheTTL);
            return result;
        }

        public async Task<List<CategoryDTO>> GetAllCategoriesAsync()
        {
            var cacheKey = "all_categories";
            var cached = await _cacheService.GetFromCacheAsync<List<CategoryDTO>>(cacheKey);
            if (cached != null) return cached;

            using var context = await _dbQuery.CreateContextAsync();
            var categories = await context.Categories.AsNoTracking().ToListAsync();

            // Build hierarchy in memory
            var lookup = categories.ToDictionary(c => c.CategoryId, c => new CategoryDTO
            {
                CategoryId = c.CategoryId,
                CategoryName = c.CategoryName ?? string.Empty,
                ParentCategoryId = c.ParentCategoryId,
                CreatedAt = c.CreatedAt,
                LastModified = c.LastModified
            });

            var rootCategories = new List<CategoryDTO>();

            foreach (var catDto in lookup.Values)
            {
                if (catDto.ParentCategoryId.HasValue && lookup.TryGetValue(catDto.ParentCategoryId.Value, out var parent))
                {
                    parent.SubCategories.Add(catDto);
                }
                else
                {
                    rootCategories.Add(catDto);
                }
            }

            await _cacheService.AddToCacheAsync(cacheKey, rootCategories, DefaultCacheTTL);
            return rootCategories;
        }

        public async Task UpdateCategoryLastModifiedAsync(int categoryId)
        {
            using var context = await _dbQuery.CreateContextAsync();
            var category = await context.Categories.FindAsync(categoryId);
            if (category != null)
            {
                category.LastModified = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
                await _cacheService.InvalidateCachePatternAsync("all_categories");
            }
        }

        public async Task<List<CategoryDTO>> SearchCategoriesAsync(string query, int limit = 100, string sortBy = "name_asc")
        {
            using var context = await _dbQuery.CreateContextAsync();
            var queryable = context.Categories.AsQueryable();

            if (!string.IsNullOrWhiteSpace(query))
            {
                queryable = queryable.Where(c => c.CategoryName != null && c.CategoryName.Contains(query));
            }

            // Apply server-side sorting before limit
            queryable = sortBy switch
            {
                "name_desc" => queryable.OrderByDescending(c => c.CategoryName),
                "modified_desc" => queryable.OrderByDescending(c => c.LastModified),
                "created_desc" => queryable.OrderByDescending(c => c.CreatedAt),
                _ => queryable.OrderBy(c => c.CategoryName) // name_asc default
            };

            return await queryable
                .Take(limit)
                .Select(c => new CategoryDTO
                {
                    CategoryId = c.CategoryId,
                    CategoryName = c.CategoryName ?? string.Empty,
                    ParentCategoryId = c.ParentCategoryId,
                    CreatedAt = c.CreatedAt,
                    LastModified = c.LastModified
                })
                .ToListAsync();
        }

        public async Task<(List<CategoryDTO> Categories, int TotalCount)> GetCategoriesPagedAsync(string? query, int page, int pageSize, string sortBy = "name_asc")
        {
            using var context = await _dbQuery.CreateContextAsync();
            var queryable = context.Categories.AsQueryable();

            if (!string.IsNullOrWhiteSpace(query))
            {
                queryable = queryable.Where(c => c.CategoryName != null && c.CategoryName.Contains(query));
            }

            // Get total count before sorting/paging
            var totalCount = await queryable.CountAsync();

            // Apply server-side sorting
            queryable = sortBy switch
            {
                "name_desc" => queryable.OrderByDescending(c => c.CategoryName),
                "modified_desc" => queryable.OrderByDescending(c => c.LastModified),
                "created_desc" => queryable.OrderByDescending(c => c.CreatedAt),
                _ => queryable.OrderBy(c => c.CategoryName) // name_asc default
            };

            // Apply pagination
            var categories = await queryable
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(c => new CategoryDTO
                {
                    CategoryId = c.CategoryId,
                    CategoryName = c.CategoryName ?? string.Empty,
                    ParentCategoryId = c.ParentCategoryId,
                    CreatedAt = c.CreatedAt,
                    LastModified = c.LastModified
                })
                .ToListAsync();

            return (categories, totalCount);
        }

        public async Task<List<SearchSuggestionDTO>> GetSearchSuggestionsAsync(string query, int limitPerType = 5)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return [];
            }

            var normalizedQuery = query.Trim().ToLowerInvariant();
            var cacheKey = $"search_suggestions:{normalizedQuery}:{limitPerType}";

            var cached = await _cacheService.GetFromCacheAsync<List<SearchSuggestionDTO>>(cacheKey);
            if (cached != null)
            {
                return cached;
            }

            // Execute queries sequentially to avoid DbContext thread-safety issues
            // DbContext is not thread-safe, so parallel queries on same context can cause problems
            using var context = await _dbQuery.CreateContextAsync();
            var suggestions = new List<SearchSuggestionDTO>();

            suggestions.AddRange(await GetTagSuggestionsAsync(context, normalizedQuery, limitPerType));
            suggestions.AddRange(await GetArtistSuggestionsAsync(context, normalizedQuery, limitPerType));
            suggestions.AddRange(await GetAuthorSuggestionsAsync(context, normalizedQuery, limitPerType));
            suggestions.AddRange(await GetSeriesSuggestionsAsync(context, normalizedQuery, limitPerType));
            suggestions.AddRange(await GetGroupSuggestionsAsync(context, normalizedQuery, limitPerType));
            suggestions.AddRange(await GetCharacterSuggestionsAsync(context, normalizedQuery, limitPerType));
            suggestions.AddRange(await GetParodySuggestionsAsync(context, normalizedQuery, limitPerType));

            // Cache for a short time (1 minute) since suggestions can change
            await _cacheService.AddToCacheAsync(cacheKey, suggestions, ShortCacheTTL);

            return suggestions;
        }

        private static async Task<List<SearchSuggestionDTO>> GetTagSuggestionsAsync(AppDbContext context, string query, int limit)
        {
            var results = await (from t in context.Tags.AsNoTracking()
                                 where t.TagName != null && EF.Functions.ILike(t.TagName, $"%{query}%")
                                 join mt in context.MangaTags on t.TagId equals mt.TagId into tagGroup
                                 orderby t.TagName!.ToLower().StartsWith(query) ? 0 : 1, t.TagName
                                 select new
                                 {
                                     t.TagName,
                                     t.Prefix,
                                     Count = tagGroup.Count()
                                 })
                                 .Take(limit)
                                 .ToListAsync();

            return results.Select(t => new SearchSuggestionDTO
            {
                Type = "tag",
                Value = t.TagName ?? string.Empty,
                Prefix = t.Prefix,
                SearchTerm = string.IsNullOrEmpty(t.Prefix)
                    ? $"tag:{t.TagName}"
                    : $"{t.Prefix}:{t.TagName}",
                Count = t.Count
            }).ToList();
        }

        private static async Task<List<SearchSuggestionDTO>> GetArtistSuggestionsAsync(AppDbContext context, string query, int limit)
        {
            var results = await (from a in context.Artists.AsNoTracking()
                                 where a.Name != null && EF.Functions.ILike(a.Name, $"%{query}%")
                                 join ma in context.MangaArtists on a.ArtistId equals ma.ArtistId into artistGroup
                                 orderby a.Name!.ToLower().StartsWith(query) ? 0 : 1, a.Name
                                 select new
                                 {
                                     a.Name,
                                     Count = artistGroup.Count()
                                 })
                                 .Take(limit)
                                 .ToListAsync();

            return results.Select(a => new SearchSuggestionDTO
            {
                Type = "artist",
                Value = a.Name ?? string.Empty,
                SearchTerm = $"artist:{a.Name}",
                Count = a.Count
            }).ToList();
        }

        private static async Task<List<SearchSuggestionDTO>> GetAuthorSuggestionsAsync(AppDbContext context, string query, int limit)
        {
            var results = await (from a in context.Authors.AsNoTracking()
                                 where a.Name != null && EF.Functions.ILike(a.Name, $"%{query}%")
                                 join ma in context.MangaAuthors on a.AuthorId equals ma.AuthorId into authorGroup
                                 orderby a.Name!.ToLower().StartsWith(query) ? 0 : 1, a.Name
                                 select new
                                 {
                                     a.Name,
                                     Count = authorGroup.Count()
                                 })
                                 .Take(limit)
                                 .ToListAsync();

            return results.Select(a => new SearchSuggestionDTO
            {
                Type = "author",
                Value = a.Name ?? string.Empty,
                SearchTerm = $"author:{a.Name}",
                Count = a.Count
            }).ToList();
        }

        private static async Task<List<SearchSuggestionDTO>> GetSeriesSuggestionsAsync(AppDbContext context, string query, int limit)
        {
            var results = await (from s in context.Series.AsNoTracking()
                                 where s.Name != null && EF.Functions.ILike(s.Name, $"%{query}%")
                                 join ms in context.MangaSeries on s.SeriesId equals ms.SeriesId into seriesGroup
                                 orderby s.Name!.ToLower().StartsWith(query) ? 0 : 1, s.Name
                                 select new
                                 {
                                     s.Name,
                                     Count = seriesGroup.Count()
                                 })
                                 .Take(limit)
                                 .ToListAsync();

            return results.Select(s => new SearchSuggestionDTO
            {
                Type = "series",
                Value = s.Name ?? string.Empty,
                SearchTerm = $"series:{s.Name}",
                Count = s.Count
            }).ToList();
        }

        private static async Task<List<SearchSuggestionDTO>> GetGroupSuggestionsAsync(AppDbContext context, string query, int limit)
        {
            var results = await (from g in context.Groups.AsNoTracking()
                                 where g.Name != null && EF.Functions.ILike(g.Name, $"%{query}%")
                                 join mg in context.MangaGroups on g.Id equals mg.GroupId into groupGroup
                                 orderby g.Name!.ToLower().StartsWith(query) ? 0 : 1, g.Name
                                 select new
                                 {
                                     g.Name,
                                     Count = groupGroup.Count()
                                 })
                                 .Take(limit)
                                 .ToListAsync();

            return results.Select(g => new SearchSuggestionDTO
            {
                Type = "group",
                Value = g.Name ?? string.Empty,
                SearchTerm = $"group:{g.Name}",
                Count = g.Count
            }).ToList();
        }

        private static async Task<List<SearchSuggestionDTO>> GetCharacterSuggestionsAsync(AppDbContext context, string query, int limit)
        {
            var results = await (from c in context.Characters.AsNoTracking()
                                 where c.Name != null && EF.Functions.ILike(c.Name, $"%{query}%")
                                 join mc in context.MangaCharacters on c.CharacterId equals mc.CharacterId into charGroup
                                 orderby c.Name!.ToLower().StartsWith(query) ? 0 : 1, c.Name
                                 select new
                                 {
                                     c.Name,
                                     Count = charGroup.Count()
                                 })
                                 .Take(limit)
                                 .ToListAsync();

            return results.Select(c => new SearchSuggestionDTO
            {
                Type = "character",
                Value = c.Name ?? string.Empty,
                SearchTerm = $"character:{c.Name}",
                Count = c.Count
            }).ToList();
        }

        private static async Task<List<SearchSuggestionDTO>> GetParodySuggestionsAsync(AppDbContext context, string query, int limit)
        {
            // Parodies are stored as List<string> on Manga, so we need to use raw SQL for PostgreSQL array unnest
            // This query gets distinct parody values that match the search query
            var parodies = await context.Mangas
                .AsNoTracking()
                .Where(m => m.Parodies != null && m.Parodies.Any(p => EF.Functions.ILike(p, $"%{query}%")))
                .SelectMany(m => m.Parodies!)
                .Where(p => EF.Functions.ILike(p, $"%{query}%"))
                .GroupBy(p => p)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .OrderBy(p => p.Name.ToLower().StartsWith(query) ? 0 : 1)
                .ThenBy(p => p.Name)
                .Take(limit)
                .ToListAsync();

            return parodies.Select(p => new SearchSuggestionDTO
            {
                Type = "parody",
                Value = p.Name,
                SearchTerm = $"parody:{p.Name}",
                Count = p.Count
            }).ToList();
        }

        private static async Task<List<MangaDTO>> MappedMangaDTO(IQueryable<Manga> query)
        {
            return await query.Select(m => new MangaDTO
            {
                MangaId = m.MangaId,
                Title = m.Title ?? string.Empty,
                Description = m.Description,
                ThumbnailPath = m.ThumbnailPath,
                FilePath = m.FilePath,
                Rating = m.Rating,
                Status = m.Status,
                // Map other fields as needed... matches existing DTO mapping pattern in repository
                MangaTags = m.MangaTags.Select(mt => new MangaTagDto { TagName = mt.Tag != null ? mt.Tag.TagName : string.Empty }).ToList()
            }).ToListAsync();
        }

        public async Task<MangaDTO?> GetByIdAsync(int id, bool includeNavigationProperties = false)
        {
            try
            {
                _logger.LogInformation("Fetching Manga with ID {Id} from cache or database.", id);
                var cacheKey = includeNavigationProperties ? $"{MANGA_ID_DETAILS_PREFIX}{id}" : $"{MANGA_ID_PREFIX}{id}";

                var cachedData = await _cacheService.GetFromCacheAsync<MangaDTO>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogInformation("Manga with ID {Id} retrieved from cache.", id);
                    return cachedData;
                }

                _logger.LogInformation("Manga with ID {Id} not found in cache. Fetching from database.", id);
                var query = await _dbQuery.QueryAsync();

                // Use AsNoTracking for better performance when we don't need to track entities
                query = query.AsNoTracking();

                var mangaDto = await query
                    .Where(m => m.MangaId == id)
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title ?? string.Empty,
                        Description = m.Description,
                        Publisher = m.Publisher,
                        Parodies = m.Parodies ?? new List<string>(),
                        PublicationDate = m.PublicationDate,
                        ThumbnailPath = m.ThumbnailPath,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        FileSize = m.FileSize,
                        DateAdded = m.DateAdded ?? DateTimeOffset.UtcNow,
                        DateUpdated = m.DateUpdated ?? DateTimeOffset.UtcNow,
                        DateRead = m.DateRead,
                        DateCompleted = m.DateCompleted,
                        Rating = m.Rating,
                        Status = m.Status,
                        Source = m.Source,
                        SourceId = m.SourceId,
                        SourceUrl = m.SourceUrl,
                        URL = m.URL,
                        TotalPages = m.TotalPages,
                        ExternalUrl = m.ExternalUrl,
                        Language = m.Language,
                        Characters = m.Characters ?? new List<string>(),
                        ThumbnailLastModified = m.ThumbnailLastModified,
                        Locations = m.Locations ?? new List<string>(),
                        CreatedAt = m.CreatedAt,
                        LastModified = m.LastModified,
                        PublishedOn = m.PublishedOn,
                        ViewCount = m.ViewCount,
                        SearchCount = m.SearchCount,
                        LastViewed = m.LastViewed,
                        LastSearched = m.LastSearched,

                        MangaPages = includeNavigationProperties ? m.MangaPages.Select(mp => new MangaPageDto
                        {
                            MangaPageId = mp.MangaPageId,
                            MangaId = mp.MangaId,
                            PageNumber = mp.PageNumber,
                            PageImagePath = mp.PageImagePath,
                            ThumbnailImagePath = mp.ThumbnailImagePath
                        }).ToList() : new List<MangaPageDto>(),

                        MangaTags = includeNavigationProperties ? m.MangaTags.Select(mt => new MangaTagDto
                        {
                            MangaTagId = mt.MangaTagId,
                            MangaId = mt.MangaId,
                            TagId = mt.TagId,
                            TagName = mt.Tag!.TagName ?? string.Empty,
                            Prefix = mt.Tag!.Prefix
                        }).ToList() : new List<MangaTagDto>(),

                        MangaAuthors = includeNavigationProperties ? m.MangaAuthors.Select(ma => new MangaAuthorDTO
                        {
                            MangaId = ma.MangaId,
                            AuthorId = ma.AuthorId,
                            Name = ma.Author!.Name ?? string.Empty,
                            Description = ma.Author!.Description
                        }).ToList() : new List<MangaAuthorDTO>(),

                        MangaArtists = includeNavigationProperties ? m.MangaArtists.Select(ma => new MangaArtistDTO
                        {
                            MangaId = ma.MangaId,
                            ArtistId = ma.ArtistId,
                            Name = ma.Artist!.Name ?? string.Empty,
                            Description = ma.Artist!.Description
                        }).ToList() : new List<MangaArtistDTO>(),

                        MangaSeries = includeNavigationProperties ? m.MangaSeries.Select(ms => new MangaSeriesDTO
                        {
                            MangaId = ms.MangaId,
                            SeriesId = ms.SeriesId,
                            Name = ms.Series!.Name ?? string.Empty
                        }).ToList() : new List<MangaSeriesDTO>(),

                        MangaEvents = includeNavigationProperties ? m.MangaEvents.Select(me => new MangaEventDTO
                        {
                            MangaId = me.MangaId,
                            EventId = me.EventId,
                            Name = me.Event!.Name ?? string.Empty
                        }).ToList() : new List<MangaEventDTO>(),

                        MangaGroups = includeNavigationProperties ? m.MangaGroups.Select(mg => new MangaGroupDTO
                        {
                            MangaId = mg.MangaId,
                            GroupId = mg.GroupId,
                            Name = mg.Group!.Name ?? string.Empty
                        }).ToList() : new List<MangaGroupDTO>(),

                        MangaMagazines = includeNavigationProperties ? m.MangaMagazines.Select(mm => new MangaMagazineDTO
                        {
                            MangaId = mm.MangaId,
                            MagazineId = mm.MagazineId,
                            Name = mm.Magazine!.Name ?? string.Empty
                        }).ToList() : new List<MangaMagazineDTO>()
                    })
                    .FirstOrDefaultAsync();

                if (mangaDto == null)
                {
                    _logger.LogInformation("Manga with ID {Id} not found in database.", id);
                    return null;
                }

                await _cacheService.AddToCacheAsync(cacheKey, mangaDto, DefaultCacheTTL);
                _logger.LogInformation("Manga with ID {Id} fetched from database and cached.", id);
                return mangaDto;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the manga with ID {Id}.", id);
                throw;
            }
        }

        public async Task<List<MangaDTO>> GetAllAsync(bool includeNavigationProperties = false)
        {
            try
            {
                _logger.LogInformation("Fetching all manga from cache or database.");
                var cacheKey = includeNavigationProperties ? MANGA_ALL_DETAILS_PREFIX : MANGA_ALL_PREFIX;

                var cachedData = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogDebug("All manga retrieved from cache.");
                    return cachedData;
                }

                _logger.LogDebug("All manga not found in cache. Fetching from database.");
                var query = await _dbQuery.QueryAsync();

                // Use AsNoTracking for better performance when we don't need to track entities
                query = query.AsNoTracking();

                if (includeNavigationProperties)
                {
                    query = IncludeAllNavigationProperties(query);
                }

                // Use a more efficient projection directly in the query
                var mangaDtos = await query
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title,
                        Description = m.Description,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        ThumbnailPath = m.ThumbnailPath,
                        FileSize = m.FileSize,
                        TotalPages = m.TotalPages,
                        ViewCount = m.ViewCount,
                        SearchCount = m.SearchCount,
                        Status = m.Status,
                        Language = m.Language,
                        DateAdded = m.DateAdded,
                        DateUpdated = m.DateUpdated,
                        LastViewed = m.LastViewed,
                        LastSearched = m.LastSearched
                    })
                    .ToListAsync();

                await _cacheService.AddToCacheAsync(cacheKey, mangaDtos, LongCacheTTL); // Use longer cache time
                _logger.LogDebug("All manga fetched from database and cached.");
                return mangaDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting all manga");
                throw;
            }
        }

        public async Task<List<MangaDTO>> GetByTagAsync(int tagId, bool includeNavigationProperties = false)
        {
            try
            {
                _logger.LogInformation("Fetching manga with tag ID {TagId} from cache or database.", tagId);
                var cacheKey = includeNavigationProperties ? $"{MANGA_TAG_DETAILS_PREFIX}{tagId}" : $"{MANGA_TAG_PREFIX}{tagId}";

                var cachedData = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogInformation("Manga with tag ID {TagId} retrieved from cache.", tagId);
                    return cachedData;
                }

                _logger.LogInformation("Manga with tag ID {TagId} not found in cache. Fetching from database.", tagId);
                var query = (await _dbQuery.QueryAsync())
                    .Where(m => m.MangaTags.Any(mt => mt.TagId == tagId))
                    .AsNoTracking();

                var mangaDtos = await query.Select(m => new MangaDTO
                {
                    MangaId = m.MangaId,
                    Title = m.Title ?? string.Empty,
                    Description = m.Description,
                    Publisher = m.Publisher,
                    Parodies = m.Parodies ?? new List<string>(),
                    PublicationDate = m.PublicationDate,
                    ThumbnailPath = m.ThumbnailPath,
                    FilePath = m.FilePath,
                    FileHash = m.FileHash,
                    FileSize = m.FileSize,
                    DateAdded = m.DateAdded ?? DateTimeOffset.UtcNow,
                    DateUpdated = m.DateUpdated ?? DateTimeOffset.UtcNow,
                    DateRead = m.DateRead,
                    DateCompleted = m.DateCompleted,
                    Rating = m.Rating,
                    Status = m.Status,
                    Source = m.Source,
                    SourceId = m.SourceId,
                    SourceUrl = m.SourceUrl,
                    URL = m.URL,
                    TotalPages = m.TotalPages,
                    ExternalUrl = m.ExternalUrl,
                    Language = m.Language,
                    Characters = m.Characters ?? new List<string>(),
                    ThumbnailLastModified = m.ThumbnailLastModified,
                    Locations = m.Locations ?? new List<string>(),
                    CreatedAt = m.CreatedAt,
                    LastModified = m.LastModified,
                    PublishedOn = m.PublishedOn,
                    ViewCount = m.ViewCount,
                    SearchCount = m.SearchCount,
                    LastViewed = m.LastViewed,
                    LastSearched = m.LastSearched,

                    MangaPages = includeNavigationProperties ? m.MangaPages.Select(mp => new MangaPageDto
                    {
                        MangaPageId = mp.MangaPageId,
                        MangaId = mp.MangaId,
                        PageNumber = mp.PageNumber,
                        PageImagePath = mp.PageImagePath,
                        ThumbnailImagePath = mp.ThumbnailImagePath
                    }).ToList() : new List<MangaPageDto>(),

                    MangaTags = includeNavigationProperties ? m.MangaTags.Select(mt => new MangaTagDto
                    {
                        MangaTagId = mt.MangaTagId,
                        MangaId = mt.MangaId,
                        TagId = mt.TagId,
                        TagName = mt.Tag!.TagName ?? string.Empty,
                        Prefix = mt.Tag!.Prefix
                    }).ToList() : new List<MangaTagDto>(),

                    MangaAuthors = includeNavigationProperties ? m.MangaAuthors.Select(ma => new MangaAuthorDTO
                    {
                        MangaId = ma.MangaId,
                        AuthorId = ma.AuthorId,
                        Name = ma.Author!.Name ?? string.Empty,
                        Description = ma.Author!.Description
                    }).ToList() : new List<MangaAuthorDTO>(),

                    MangaArtists = includeNavigationProperties ? m.MangaArtists.Select(ma => new MangaArtistDTO
                    {
                        MangaId = ma.MangaId,
                        ArtistId = ma.ArtistId,
                        Name = ma.Artist!.Name ?? string.Empty,
                        Description = ma.Artist!.Description
                    }).ToList() : new List<MangaArtistDTO>(),

                    MangaSeries = includeNavigationProperties ? m.MangaSeries.Select(ms => new MangaSeriesDTO
                    {
                        MangaId = ms.MangaId,
                        SeriesId = ms.SeriesId,
                        Name = ms.Series!.Name ?? string.Empty
                    }).ToList() : new List<MangaSeriesDTO>(),

                    MangaEvents = includeNavigationProperties ? m.MangaEvents.Select(me => new MangaEventDTO
                    {
                        MangaId = me.MangaId,
                        EventId = me.EventId,
                        Name = me.Event!.Name ?? string.Empty
                    }).ToList() : new List<MangaEventDTO>(),

                    MangaGroups = includeNavigationProperties ? m.MangaGroups.Select(mg => new MangaGroupDTO
                    {
                        MangaId = mg.MangaId,
                        GroupId = mg.GroupId,
                        Name = mg.Group!.Name ?? string.Empty
                    }).ToList() : new List<MangaGroupDTO>(),

                    MangaMagazines = includeNavigationProperties ? m.MangaMagazines.Select(mm => new MangaMagazineDTO
                    {
                        MangaId = mm.MangaId,
                        MagazineId = mm.MagazineId,
                        Name = mm.Magazine!.Name ?? string.Empty
                    }).ToList() : new List<MangaMagazineDTO>()
                }).ToListAsync();

                await _cacheService.AddToCacheAsync(cacheKey, mangaDtos, DefaultCacheTTL);
                _logger.LogInformation("Manga with tag ID {TagId} fetched from database and cached.", tagId);
                return mangaDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting manga by tag ID: {TagId}", tagId);
                throw;
            }
        }

        public async Task<List<MangaDTO>> GetByAuthorAsync(int authorId, bool includeNavigationProperties = false)
        {
            try
            {
                _logger.LogInformation("Fetching manga with author ID {AuthorId} from cache or database.", authorId);
                var cacheKey = includeNavigationProperties ? $"{MANGA_AUTHOR_DETAILS_PREFIX}{authorId}" : $"{MANGA_AUTHOR_PREFIX}{authorId}";

                var cachedData = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogInformation("Manga with author ID {AuthorId} retrieved from cache.", authorId);
                    return cachedData;
                }

                _logger.LogInformation("Manga with author ID {AuthorId} not found in cache. Fetching from database.", authorId);
                var query = (await _dbQuery.QueryAsync())
                    .Where(m => m.MangaAuthors.Any(ma => ma.AuthorId == authorId))
                    .AsNoTracking();

                var mangaDtos = await query.Select(m => new MangaDTO
                {
                    MangaId = m.MangaId,
                    Title = m.Title ?? string.Empty,
                    Description = m.Description,
                    Publisher = m.Publisher,
                    Parodies = m.Parodies ?? new List<string>(),
                    PublicationDate = m.PublicationDate,
                    ThumbnailPath = m.ThumbnailPath,
                    FilePath = m.FilePath,
                    FileHash = m.FileHash,
                    FileSize = m.FileSize,
                    DateAdded = m.DateAdded ?? DateTimeOffset.UtcNow,
                    DateUpdated = m.DateUpdated ?? DateTimeOffset.UtcNow,
                    DateRead = m.DateRead,
                    DateCompleted = m.DateCompleted,
                    Rating = m.Rating,
                    Status = m.Status,
                    Source = m.Source,
                    SourceId = m.SourceId,
                    SourceUrl = m.SourceUrl,
                    URL = m.URL,
                    TotalPages = m.TotalPages,
                    ExternalUrl = m.ExternalUrl,
                    Language = m.Language,
                    Characters = m.Characters ?? new List<string>(),
                    ThumbnailLastModified = m.ThumbnailLastModified,
                    Locations = m.Locations ?? new List<string>(),
                    CreatedAt = m.CreatedAt,
                    LastModified = m.LastModified,
                    PublishedOn = m.PublishedOn,
                    ViewCount = m.ViewCount,
                    SearchCount = m.SearchCount,
                    LastViewed = m.LastViewed,
                    LastSearched = m.LastSearched,

                    MangaPages = includeNavigationProperties ? m.MangaPages.Select(mp => new MangaPageDto
                    {
                        MangaPageId = mp.MangaPageId,
                        MangaId = mp.MangaId,
                        PageNumber = mp.PageNumber,
                        PageImagePath = mp.PageImagePath,
                        ThumbnailImagePath = mp.ThumbnailImagePath
                    }).ToList() : new List<MangaPageDto>(),

                    MangaTags = includeNavigationProperties ? m.MangaTags.Select(mt => new MangaTagDto
                    {
                        MangaTagId = mt.MangaTagId,
                        MangaId = mt.MangaId,
                        TagId = mt.TagId,
                        TagName = mt.Tag!.TagName ?? string.Empty,
                        Prefix = mt.Tag!.Prefix
                    }).ToList() : new List<MangaTagDto>(),

                    MangaAuthors = includeNavigationProperties ? m.MangaAuthors.Select(ma => new MangaAuthorDTO
                    {
                        MangaId = ma.MangaId,
                        AuthorId = ma.AuthorId,
                        Name = ma.Author!.Name ?? string.Empty,
                        Description = ma.Author!.Description
                    }).ToList() : new List<MangaAuthorDTO>(),

                    MangaArtists = includeNavigationProperties ? m.MangaArtists.Select(ma => new MangaArtistDTO
                    {
                        MangaId = ma.MangaId,
                        ArtistId = ma.ArtistId,
                        Name = ma.Artist!.Name ?? string.Empty,
                        Description = ma.Artist!.Description
                    }).ToList() : new List<MangaArtistDTO>(),

                    MangaSeries = includeNavigationProperties ? m.MangaSeries.Select(ms => new MangaSeriesDTO
                    {
                        MangaId = ms.MangaId,
                        SeriesId = ms.SeriesId,
                        Name = ms.Series!.Name ?? string.Empty
                    }).ToList() : new List<MangaSeriesDTO>(),

                    MangaEvents = includeNavigationProperties ? m.MangaEvents.Select(me => new MangaEventDTO
                    {
                        MangaId = me.MangaId,
                        EventId = me.EventId,
                        Name = me.Event!.Name ?? string.Empty
                    }).ToList() : new List<MangaEventDTO>(),

                    MangaGroups = includeNavigationProperties ? m.MangaGroups.Select(mg => new MangaGroupDTO
                    {
                        MangaId = mg.MangaId,
                        GroupId = mg.GroupId,
                        Name = mg.Group!.Name ?? string.Empty
                    }).ToList() : new List<MangaGroupDTO>(),

                    MangaMagazines = includeNavigationProperties ? m.MangaMagazines.Select(mm => new MangaMagazineDTO
                    {
                        MangaId = mm.MangaId,
                        MagazineId = mm.MagazineId,
                        Name = mm.Magazine!.Name ?? string.Empty
                    }).ToList() : new List<MangaMagazineDTO>()
                }).ToListAsync();

                await _cacheService.AddToCacheAsync(cacheKey, mangaDtos, DefaultCacheTTL);
                _logger.LogInformation("Manga with author ID {AuthorId} fetched from database and cached.", authorId);
                return mangaDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting manga by author ID: {AuthorId}", authorId);
                throw;
            }
        }

        public async Task<List<MangaDTO>> GetBySeriesAsync(int seriesId, bool includeNavigationProperties = false)
        {
            try
            {
                _logger.LogInformation("Fetching manga with series ID {SeriesId} from cache or database.", seriesId);
                var cacheKey = includeNavigationProperties ? $"{MANGA_SERIES_DETAILS_PREFIX}{seriesId}" : $"{MANGA_SERIES_PREFIX}{seriesId}";

                var cachedData = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogInformation("Manga with series ID {SeriesId} retrieved from cache.", seriesId);
                    return cachedData;
                }

                _logger.LogInformation("Manga with series ID {SeriesId} not found in cache. Fetching from database.", seriesId);
                var query = (await _dbQuery.QueryAsync())
                    .Where(m => m.MangaSeries.Any(ms => ms.SeriesId == seriesId))
                    .AsNoTracking();

                var mangaDtos = await query.Select(m => new MangaDTO
                {
                    MangaId = m.MangaId,
                    Title = m.Title ?? string.Empty,
                    Description = m.Description,
                    Publisher = m.Publisher,
                    Parodies = m.Parodies ?? new List<string>(),
                    PublicationDate = m.PublicationDate,
                    ThumbnailPath = m.ThumbnailPath,
                    FilePath = m.FilePath,
                    FileHash = m.FileHash,
                    FileSize = m.FileSize,
                    DateAdded = m.DateAdded ?? DateTimeOffset.UtcNow,
                    DateUpdated = m.DateUpdated ?? DateTimeOffset.UtcNow,
                    DateRead = m.DateRead,
                    DateCompleted = m.DateCompleted,
                    Rating = m.Rating,
                    Status = m.Status,
                    Source = m.Source,
                    SourceId = m.SourceId,
                    SourceUrl = m.SourceUrl,
                    URL = m.URL,
                    TotalPages = m.TotalPages,
                    ExternalUrl = m.ExternalUrl,
                    Language = m.Language,
                    Characters = m.Characters ?? new List<string>(),
                    ThumbnailLastModified = m.ThumbnailLastModified,
                    Locations = m.Locations ?? new List<string>(),
                    CreatedAt = m.CreatedAt,
                    LastModified = m.LastModified,
                    PublishedOn = m.PublishedOn,
                    ViewCount = m.ViewCount,
                    SearchCount = m.SearchCount,
                    LastViewed = m.LastViewed,
                    LastSearched = m.LastSearched,

                    MangaPages = includeNavigationProperties ? m.MangaPages.Select(mp => new MangaPageDto
                    {
                        MangaPageId = mp.MangaPageId,
                        MangaId = mp.MangaId,
                        PageNumber = mp.PageNumber,
                        PageImagePath = mp.PageImagePath,
                        ThumbnailImagePath = mp.ThumbnailImagePath
                    }).ToList() : new List<MangaPageDto>(),

                    MangaTags = includeNavigationProperties ? m.MangaTags.Select(mt => new MangaTagDto
                    {
                        MangaTagId = mt.MangaTagId,
                        MangaId = mt.MangaId,
                        TagId = mt.TagId,
                        TagName = mt.Tag!.TagName ?? string.Empty,
                        Prefix = mt.Tag!.Prefix
                    }).ToList() : new List<MangaTagDto>(),

                    MangaAuthors = includeNavigationProperties ? m.MangaAuthors.Select(ma => new MangaAuthorDTO
                    {
                        MangaId = ma.MangaId,
                        AuthorId = ma.AuthorId,
                        Name = ma.Author!.Name ?? string.Empty,
                        Description = ma.Author!.Description
                    }).ToList() : new List<MangaAuthorDTO>(),

                    MangaArtists = includeNavigationProperties ? m.MangaArtists.Select(ma => new MangaArtistDTO
                    {
                        MangaId = ma.MangaId,
                        ArtistId = ma.ArtistId,
                        Name = ma.Artist!.Name ?? string.Empty,
                        Description = ma.Artist!.Description
                    }).ToList() : new List<MangaArtistDTO>(),

                    MangaSeries = includeNavigationProperties ? m.MangaSeries.Select(ms => new MangaSeriesDTO
                    {
                        MangaId = ms.MangaId,
                        SeriesId = ms.SeriesId,
                        Name = ms.Series!.Name ?? string.Empty
                    }).ToList() : new List<MangaSeriesDTO>(),

                    MangaEvents = includeNavigationProperties ? m.MangaEvents.Select(me => new MangaEventDTO
                    {
                        MangaId = me.MangaId,
                        EventId = me.EventId,
                        Name = me.Event!.Name ?? string.Empty
                    }).ToList() : new List<MangaEventDTO>(),

                    MangaGroups = includeNavigationProperties ? m.MangaGroups.Select(mg => new MangaGroupDTO
                    {
                        MangaId = mg.MangaId,
                        GroupId = mg.GroupId,
                        Name = mg.Group!.Name ?? string.Empty
                    }).ToList() : new List<MangaGroupDTO>(),

                    MangaMagazines = includeNavigationProperties ? m.MangaMagazines.Select(mm => new MangaMagazineDTO
                    {
                        MangaId = mm.MangaId,
                        MagazineId = mm.MagazineId,
                        Name = mm.Magazine!.Name ?? string.Empty
                    }).ToList() : new List<MangaMagazineDTO>()
                }).ToListAsync();

                await _cacheService.AddToCacheAsync(cacheKey, mangaDtos, DefaultCacheTTL);
                _logger.LogInformation("Manga with series ID {SeriesId} fetched from database and cached.", seriesId);
                return mangaDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting manga by series ID: {SeriesId}", seriesId);
                throw;
            }
        }

        public async Task<(List<MangaDTO> Items, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, bool includeNavigationProperties = false)
        {
            try
            {
                _logger.LogInformation("Fetching paged manga (page {PageNumber}, size {PageSize})", pageNumber, pageSize);
                var cacheKey = includeNavigationProperties
                    ? $"{MANGA_ALL_DETAILS_PREFIX}_{pageNumber}_{pageSize}"
                    : $"{MANGA_ALL_PREFIX}_{pageNumber}_{pageSize}";

                var cachedData = await _cacheService.GetFromCacheAsync<(List<MangaDTO>, int)>(cacheKey);

                if (cachedData.Item1 != null)
                {
                    _logger.LogInformation("Paged manga (page {PageNumber}, size {PageSize}) retrieved from cache.", pageNumber, pageSize);
                    return cachedData;
                }

                _logger.LogInformation("Paged manga (page {PageNumber}, size {PageSize}) not found in cache. Fetching from database.", pageNumber, pageSize);
                var query = await _dbQuery.QueryAsync();

                // Get total count before pagination
                var totalCount = await _dbQuery.CountAsync(m => true);

                // Apply pagination and project directly
                var mangaDtos = await query
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .AsSplitQuery()
                    .TagWith("GetPagedAsync")
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title ?? string.Empty,
                        Description = m.Description,
                        Publisher = m.Publisher,
                        Parodies = m.Parodies ?? new List<string>(),
                        PublicationDate = m.PublicationDate,
                        ThumbnailPath = m.ThumbnailPath,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        FileSize = m.FileSize,
                        DateAdded = m.DateAdded ?? DateTimeOffset.UtcNow,
                        DateUpdated = m.DateUpdated ?? DateTimeOffset.UtcNow,
                        DateRead = m.DateRead,
                        DateCompleted = m.DateCompleted,
                        Rating = m.Rating,
                        Status = m.Status,
                        Source = m.Source,
                        SourceId = m.SourceId,
                        SourceUrl = m.SourceUrl,
                        URL = m.URL,
                        TotalPages = m.TotalPages,
                        ExternalUrl = m.ExternalUrl,
                        Language = m.Language,
                        Characters = m.Characters ?? new List<string>(),
                        ThumbnailLastModified = m.ThumbnailLastModified,
                        Locations = m.Locations ?? new List<string>(),
                        CreatedAt = m.CreatedAt,
                        LastModified = m.LastModified,
                        PublishedOn = m.PublishedOn,
                        ViewCount = m.ViewCount,
                        SearchCount = m.SearchCount,
                        LastViewed = m.LastViewed,
                        LastSearched = m.LastSearched,

                        MangaPages = includeNavigationProperties ? m.MangaPages.Select(mp => new MangaPageDto
                        {
                            MangaPageId = mp.MangaPageId,
                            MangaId = mp.MangaId,
                            PageNumber = mp.PageNumber,
                            PageImagePath = mp.PageImagePath,
                            ThumbnailImagePath = mp.ThumbnailImagePath
                        }).ToList() : new List<MangaPageDto>(),

                        MangaTags = includeNavigationProperties ? m.MangaTags.Select(mt => new MangaTagDto
                        {
                            MangaTagId = mt.MangaTagId,
                            MangaId = mt.MangaId,
                            TagId = mt.TagId,
                            TagName = mt.Tag!.TagName ?? string.Empty,
                            Prefix = mt.Tag!.Prefix
                        }).ToList() : new List<MangaTagDto>(),

                        MangaAuthors = includeNavigationProperties ? m.MangaAuthors.Select(ma => new MangaAuthorDTO
                        {
                            MangaId = ma.MangaId,
                            AuthorId = ma.AuthorId,
                            Name = ma.Author!.Name ?? string.Empty,
                            Description = ma.Author!.Description
                        }).ToList() : new List<MangaAuthorDTO>(),

                        MangaArtists = includeNavigationProperties ? m.MangaArtists.Select(ma => new MangaArtistDTO
                        {
                            MangaId = ma.MangaId,
                            ArtistId = ma.ArtistId,
                            Name = ma.Artist!.Name ?? string.Empty,
                            Description = ma.Artist!.Description
                        }).ToList() : new List<MangaArtistDTO>(),

                        MangaSeries = includeNavigationProperties ? m.MangaSeries.Select(ms => new MangaSeriesDTO
                        {
                            MangaId = ms.MangaId,
                            SeriesId = ms.SeriesId,
                            Name = ms.Series!.Name ?? string.Empty
                        }).ToList() : new List<MangaSeriesDTO>(),

                        MangaEvents = includeNavigationProperties ? m.MangaEvents.Select(me => new MangaEventDTO
                        {
                            MangaId = me.MangaId,
                            EventId = me.EventId,
                            Name = me.Event!.Name ?? string.Empty
                        }).ToList() : new List<MangaEventDTO>(),

                        MangaGroups = includeNavigationProperties ? m.MangaGroups.Select(mg => new MangaGroupDTO
                        {
                            MangaId = mg.MangaId,
                            GroupId = mg.GroupId,
                            Name = mg.Group!.Name ?? string.Empty
                        }).ToList() : new List<MangaGroupDTO>(),

                        MangaMagazines = includeNavigationProperties ? m.MangaMagazines.Select(mm => new MangaMagazineDTO
                        {
                            MangaId = mm.MangaId,
                            MagazineId = mm.MagazineId,
                            Name = mm.Magazine!.Name ?? string.Empty
                        }).ToList() : new List<MangaMagazineDTO>()
                    })
                    .ToListAsync();

                var result = (mangaDtos, totalCount);
                await _cacheService.AddToCacheAsync(cacheKey, result, DefaultCacheTTL);
                _logger.LogInformation("Paged manga (page {PageNumber}, size {PageSize}) fetched from database and cached.", pageNumber, pageSize);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting paged manga");
                throw;
            }
        }

        public async Task<bool> ExistsAsync(int id)
        {
            try
            {
                return await _dbQuery.AnyAsync(m => m.MangaId == id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while checking existence of manga with ID: {Id}", id);
                throw;
            }
        }

        public async Task<List<MangaDTO>> SearchAsync(string searchTerm, int pageNumber, int pageSize, bool includeNavigationProperties = false)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(searchTerm))
                {
                    return [];
                }

                // Normalize search term
                searchTerm = searchTerm.Trim();

                _logger.LogDebug("Searching for manga with term '{SearchTerm}' (page {PageNumber}, size {PageSize})", searchTerm, pageNumber, pageSize);
                var cacheKey = includeNavigationProperties
                    ? $"{MANGA_ALL_DETAILS_PREFIX}_{searchTerm}_{pageNumber}_{pageSize}"
                    : $"{MANGA_ALL_PREFIX}_{searchTerm}_{pageNumber}_{pageSize}";

                var cachedData = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogDebug("Search results for '{SearchTerm}' retrieved from cache.", searchTerm);
                    return cachedData;
                }

                _logger.LogDebug("Search results for '{SearchTerm}' not found in cache. Fetching from database.", searchTerm);
                var query = await _dbQuery.QueryAsync();

                // Always use AsNoTracking for search operations
                query = query.AsNoTracking();

                // Use EF.Functions.ILike for PostgreSQL for better performance with indexes
                query = query.Where(m =>
                    EF.Functions.ILike(m.Title ?? "", $"%{searchTerm}%") ||
                    EF.Functions.ILike(m.Description ?? "", $"%{searchTerm}%") ||
                    m.MangaTags.Any(mt => EF.Functions.ILike(mt.Tag!.TagName ?? "", $"%{searchTerm}%")) ||
                    m.MangaAuthors.Any(ma => EF.Functions.ILike(ma.Author!.Name ?? "", $"%{searchTerm}%")) ||
                    m.MangaArtists.Any(ma => EF.Functions.ILike(ma.Artist!.Name ?? "", $"%{searchTerm}%")) ||
                    m.MangaSeries.Any(ms => EF.Functions.ILike(ms.Series!.Name ?? "", $"%{searchTerm}%"))
                );

                // Only include navigation properties if needed
                if (includeNavigationProperties)
                {
                    query = IncludeAllNavigationProperties(query);
                }

                // Apply pagination and ordering for consistent results
                query = query
                    .OrderBy(m => m.MangaId) // Ensure consistent ordering
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize);

                if (includeNavigationProperties)
                {
                    query = query.AsSplitQuery();
                }

                query = query.TagWith("SearchAsync"); // Tag for easier profiling

                // Use direct projection for better performance
                var mangaDtos = await query
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title,
                        Description = m.Description,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        ThumbnailPath = m.ThumbnailPath,
                        FileSize = m.FileSize,
                        TotalPages = m.TotalPages,
                        ViewCount = m.ViewCount,
                        SearchCount = m.SearchCount,
                        Status = m.Status,
                        Language = m.Language,
                        DateAdded = m.DateAdded,
                        DateUpdated = m.DateUpdated,
                        LastViewed = m.LastViewed,
                        LastSearched = m.LastSearched
                    })
                    .ToListAsync();

                // Update search counts asynchronously using Hangfire for better reliability
                var mangaIds = mangaDtos.Select(m => m.MangaId).ToList();
                if (mangaIds.Count > 0 && _backgroundJobClient != null)
                {
                    _backgroundJobClient.Enqueue(() => UpdateSearchCountsAsync(mangaIds));
                }

                await _cacheService.AddToCacheAsync(cacheKey, mangaDtos, DefaultCacheTTL);

                return mangaDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error searching for manga with term: {SearchTerm}", searchTerm);
                return [];
            }
        }

        public async Task<(List<MangaDTO> Items, int TotalCount)> AdvancedSearchAsync(AdvancedSearchRequest request)
        {
            try
            {
                // Validate and normalize request
                request.PageNumber = Math.Max(1, request.PageNumber);
                request.PageSize = Math.Clamp(request.PageSize, 1, 100);

                _logger.LogDebug("Advanced search with filters: Term={Term}, Tags={TagCount}, Authors={AuthorCount}, PageNumber={Page}, PageSize={Size}",
                    request.Term, request.TagIds?.Count ?? 0, request.AuthorIds?.Count ?? 0, request.PageNumber, request.PageSize);

                // Build cache key from request parameters
                var cacheKeyParts = new List<string> { "advsearch" };
                if (!string.IsNullOrEmpty(request.Query)) cacheKeyParts.Add($"q:{request.Query}");
                if (!string.IsNullOrEmpty(request.Term)) cacheKeyParts.Add($"t:{request.Term}");
                if (request.TagIds?.Count > 0) cacheKeyParts.Add($"tags:{string.Join(",", request.TagIds.OrderBy(x => x))}");
                if (request.CategoryIds?.Count > 0) cacheKeyParts.Add($"categories:{string.Join(",", request.CategoryIds.OrderBy(x => x))}");
                if (request.AuthorIds?.Count > 0) cacheKeyParts.Add($"authors:{string.Join(",", request.AuthorIds.OrderBy(x => x))}");
                if (request.ArtistIds?.Count > 0) cacheKeyParts.Add($"artists:{string.Join(",", request.ArtistIds.OrderBy(x => x))}");
                if (request.SeriesIds?.Count > 0) cacheKeyParts.Add($"series:{string.Join(",", request.SeriesIds.OrderBy(x => x))}");
                if (!string.IsNullOrEmpty(request.Language)) cacheKeyParts.Add($"lang:{request.Language}");
                cacheKeyParts.Add($"sort:{request.SortBy ?? "dateAdded"}:{(request.Descending ? "desc" : "asc")}");
                cacheKeyParts.Add($"p:{request.PageNumber}:{request.PageSize}");
                var cacheKey = string.Join("_", cacheKeyParts);

                var cachedData = await _cacheService.GetFromCacheAsync<(List<MangaDTO>, int)>(cacheKey);
                if (cachedData.Item1 != null)
                {
                    _logger.LogDebug("Advanced search results retrieved from cache");
                    return cachedData;
                }

                var query = await _dbQuery.QueryAsync();
                query = query.Include(m => m.Category).AsNoTracking();

                // Apply parsed query if provided (takes precedence)
                if (!string.IsNullOrWhiteSpace(request.Query))
                {
                    var parser = new SearchQueryParser();
                    var builder = new SearchQueryBuilder();
                    var tokens = parser.Parse(request.Query);

                    _logger.LogDebug("Parsed {TokenCount} tokens from query: {Query}", tokens.Count, request.Query);

                    query = builder.BuildQuery(query, tokens);
                }
                // Apply text search filter (fallback if no Query provided)
                else if (!string.IsNullOrWhiteSpace(request.Term))
                {
                    var term = request.Term.Trim();
                    query = query.Where(m =>
                        EF.Functions.ILike(m.Title ?? "", $"%{term}%") ||
                        EF.Functions.ILike(m.Description ?? "", $"%{term}%"));
                }

                // Apply tag filter (manga must have ALL specified tags - AND logic)
                if (request.TagIds?.Count > 0)
                {
                    foreach (var tagId in request.TagIds)
                    {
                        query = query.Where(m => m.MangaTags.Any(mt => mt.TagId == tagId));
                    }
                }

                // Apply category filter (manga can match ANY of the specified categories - OR logic)
                if (request.CategoryIds?.Count > 0)
                {
                    // Expand to include all sub-category IDs
                    var expandedCategoryIds = await GetAllCategoryIdsInHierarchyAsync(request.CategoryIds);
                    query = query.Where(m => m.CategoryId.HasValue && expandedCategoryIds.Contains(m.CategoryId.Value));
                }

                // Apply author filter (manga can have ANY of the specified authors - OR logic)
                if (request.AuthorIds?.Count > 0)
                {
                    query = query.Where(m => m.MangaAuthors.Any(ma => request.AuthorIds.Contains(ma.AuthorId)));
                }

                // Apply artist filter (manga can have ANY of the specified artists - OR logic)
                if (request.ArtistIds?.Count > 0)
                {
                    query = query.Where(m => m.MangaArtists.Any(ma => request.ArtistIds.Contains(ma.ArtistId)));
                }

                // Apply series filter (manga can belong to ANY of the specified series - OR logic)
                if (request.SeriesIds?.Count > 0)
                {
                    query = query.Where(m => m.MangaSeries.Any(ms => request.SeriesIds.Contains(ms.SeriesId)));
                }

                // Apply language filter
                if (!string.IsNullOrWhiteSpace(request.Language))
                {
                    query = query.Where(m => m.Language == request.Language);
                }

                // Get total count before pagination
                var totalCount = await query.CountAsync();

                // Apply sorting
                query = request.SortBy?.ToLowerInvariant() switch
                {
                    "title" => request.Descending ? query.OrderByDescending(m => m.Title) : query.OrderBy(m => m.Title),
                    "rating" => request.Descending ? query.OrderByDescending(m => m.Rating) : query.OrderBy(m => m.Rating),
                    "lastviewed" => request.Descending ? query.OrderByDescending(m => m.LastViewed) : query.OrderBy(m => m.LastViewed),
                    "viewcount" => request.Descending ? query.OrderByDescending(m => m.ViewCount) : query.OrderBy(m => m.ViewCount),
                    "lastmodified" => request.Descending ? query.OrderByDescending(m => m.LastModified) : query.OrderBy(m => m.LastModified),
                    "dateupdated" => request.Descending ? query.OrderByDescending(m => m.DateUpdated) : query.OrderBy(m => m.DateUpdated),
                    "createdat" => request.Descending ? query.OrderByDescending(m => m.CreatedAt) : query.OrderBy(m => m.CreatedAt),
                    _ => request.Descending ? query.OrderByDescending(m => m.DateAdded) : query.OrderBy(m => m.DateAdded) // Default: dateAdded
                };

                // Apply pagination
                query = query
                    .Skip((request.PageNumber - 1) * request.PageSize)
                    .Take(request.PageSize)
                    .AsSplitQuery()
                    .TagWith("AdvancedSearchAsync");

                // Project to DTO
                var mangaDtos = await query
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title,
                        Description = m.Description,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        ThumbnailPath = m.ThumbnailPath,
                        FileSize = m.FileSize,
                        TotalPages = m.TotalPages,
                        ViewCount = m.ViewCount,
                        SearchCount = m.SearchCount,
                        Status = m.Status,
                        Language = m.Language,
                        Rating = m.Rating,
                        DateAdded = m.DateAdded,
                        DateUpdated = m.DateUpdated,
                        LastViewed = m.LastViewed,
                        MangaAuthors = m.MangaAuthors.Select(ma => new MangaAuthorDTO
                        {
                            MangaId = ma.MangaId,
                            AuthorId = ma.AuthorId,
                            Name = ma.Author!.Name ?? string.Empty
                        }).ToList(),
                        MangaArtists = m.MangaArtists.Select(ma => new MangaArtistDTO
                        {
                            MangaId = ma.MangaId,
                            ArtistId = ma.ArtistId,
                            Name = ma.Artist!.Name ?? string.Empty
                        }).ToList(),
                        MangaTags = m.MangaTags.Select(mt => new MangaTagDto
                        {
                            MangaId = mt.MangaId,
                            TagId = mt.TagId,
                            TagName = mt.Tag!.TagName ?? string.Empty
                        }).ToList()
                    })
                    .ToListAsync();

                var result = (mangaDtos, totalCount);
                await _cacheService.AddToCacheAsync(cacheKey, result, ShortCacheTTL);

                _logger.LogDebug("Advanced search returned {Count} results (total: {Total})", mangaDtos.Count, totalCount);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during advanced search");
                return ([], 0);
            }
        }

        public async Task<List<MangaDTO>> SearchByFileHashAsync(string fileHash)
        {
            try
            {
                _logger.LogDebug("Searching manga by file hash: {FileHash}", fileHash);
                var cacheKey = $"{MANGA_FILEHASH_PREFIX}{fileHash}";

                var cachedData = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogDebug("Manga with file hash {FileHash} retrieved from cache", fileHash);
                    return cachedData;
                }

                _logger.LogDebug("Manga with file hash {FileHash} not found in cache. Fetching from database", fileHash);

                // Use a more efficient query with exact match on file hash
                var query = await _dbQuery.QueryAsync();
                query = query
                    .Where(m => m.FileHash == fileHash)
                    .AsNoTracking()
                    .TagWith("SearchByFileHashAsync"); // Tag for easier profiling

                // Use a more efficient projection with only needed fields
                var mangaDtos = await query
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        ThumbnailPath = m.ThumbnailPath,
                        FileSize = m.FileSize,
                        TotalPages = m.TotalPages,
                        DateAdded = m.DateAdded,
                        DateUpdated = m.DateUpdated,
                        LastModified = m.LastModified,
                        Description = m.Description,
                        CategoryId = m.CategoryId
                    })
                    .ToListAsync();

                // Cache the result (even if empty to support negative caching)
                await _cacheService.AddToCacheAsync(cacheKey, mangaDtos, DefaultCacheTTL);

                return mangaDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error searching manga by file hash: {FileHash}", fileHash);
                return new List<MangaDTO>();
            }
        }

        public async Task<Manga?> GetByFileHashAsync(string fileHash)
        {
            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Mangas
                    .FirstOrDefaultAsync(m => m.FileHash == fileHash);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting manga by file hash: {FileHash}", fileHash);
                return null;
            }
        }

        public async Task<Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>> GetMangaMetadataMapAsync(string directoryPath)
        {
            try
            {
                _logger.LogDebug("Fetching manga metadata map for directory: {DirectoryPath}", directoryPath);

                using var context = await _dbQuery.CreateContextAsync();
                var metadata = await context.Mangas
                    .AsNoTracking()
                    .Where(m => m.FilePath != null && m.FilePath.StartsWith(directoryPath))
                    .Select(m => new
                    {
                        m.FilePath,
                        m.FileSize,
                        m.LastModified,
                        m.FileHash,
                        m.ThumbnailPath
                    })
                    .ToListAsync();

                // Group by FilePath to handle duplicates (take first entry for each path)
                // Log warning if duplicates exist
                var grouped = metadata.GroupBy(m => m.FilePath!).ToList();
                var duplicates = grouped.Where(g => g.Count() > 1).ToList();
                if (duplicates.Count > 0)
                {
                    _logger.LogWarning("Found {Count} duplicate FilePath entries in database. Duplicate paths: {Paths}",
                        duplicates.Count,
                        string.Join(", ", duplicates.Take(5).Select(g => g.Key)));
                }

                return grouped.ToDictionary(
                    g => g.Key,
                    g => (g.First().FileSize, (DateTimeOffset?)g.First().LastModified, g.First().FileHash ?? string.Empty, g.First().ThumbnailPath)
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching manga metadata map for directory: {DirectoryPath}", directoryPath);
                return new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>();
            }
        }

        public async Task<MangaDTO?> GetByFilePathAsync(string filePath)
        {
            try
            {
                _logger.LogDebug("-- GetByFilePathAsync");
                _logger.LogDebug("Searching manga by file path: {FilePath}", filePath);
                var cacheKey = $"manga:filepath:{filePath.GetHashCode()}";

                // First try to get from cache
                var cachedData = await _cacheService.GetFromCacheAsync<MangaDTO>(cacheKey);

                if (cachedData != null)
                {
                    _logger.LogDebug("Manga with file path {FilePath} retrieved from cache, TotalPages: {TotalPages}", filePath, cachedData.TotalPages);
                    return cachedData;
                }

                _logger.LogDebug("Manga with file path {FilePath} not found in cache. Fetching from database", filePath);

                // Use a more efficient query with exact match on file path
                var context = await _dbQuery.CreateContextAsync();
                var manga = await context.Mangas
                    .AsNoTracking()
                    .Where(m => m.FilePath == filePath)
                    .Select(m => new MangaDTO
                    {
                        MangaId = m.MangaId,
                        Title = m.Title,
                        FilePath = m.FilePath,
                        FileHash = m.FileHash,
                        ThumbnailPath = m.ThumbnailPath,
                        FileSize = m.FileSize,
                        TotalPages = m.TotalPages,
                        DateAdded = m.DateAdded,
                        DateUpdated = m.DateUpdated,
                        Description = m.Description,
                        Rating = m.Rating,
                        ViewCount = m.ViewCount,
                        SearchCount = m.SearchCount,
                        Status = m.Status,
                        Language = m.Language,
                        Source = m.Source,
                        SourceId = m.SourceId,
                        SourceUrl = m.SourceUrl,
                        URL = m.URL,
                        ExternalUrl = m.ExternalUrl,
                        Publisher = m.Publisher,
                        Characters = m.Characters,
                        Parodies = m.Parodies,
                        Locations = m.Locations
                    })
                    .FirstOrDefaultAsync();

                if (manga != null)
                {
                    _logger.LogDebug("Found manga with path {FilePath}, TotalPages: {TotalPages}", filePath, manga.TotalPages);
                    // Cache the result with appropriate TTL
                    await _cacheService.AddToCacheAsync(cacheKey, manga, DefaultCacheTTL);
                }
                else
                {
                    _logger.LogDebug("No manga found with path {FilePath}", filePath);
                }

                return manga;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error searching manga by file path: {FilePath}", filePath);
                return null;
            }
        }

        public async Task<Artist?> GetArtistByNameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Artists.SingleOrDefaultAsync(a => a.Name == name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting artist by name: {Name}", name);
                return null;
            }
        }

        public async Task<Author?> GetAuthorByNameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Authors.SingleOrDefaultAsync(a => a.Name == name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting author by name: {Name}", name);
                return null;
            }
        }

        public async Task<Group?> GetGroupByNameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Groups.SingleOrDefaultAsync(g => g.Name == name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting group by name: {Name}", name);
                return null;
            }
        }

        public async Task<Event?> GetEventByNameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Events.SingleOrDefaultAsync(e => e.Name == name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting event by name: {Name}", name);
                return null;
            }
        }

        public async Task<Series?> GetSeriesByNameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Series.SingleOrDefaultAsync(s => s.Name == name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting series by name: {Name}", name);
                return null;
            }
        }

        public async Task<Magazine?> GetMagazineByNameAsync(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();
                return await context.Magazines.SingleOrDefaultAsync(m => m.Name == name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting magazine by name: {Name}", name);
                return null;
            }
        }

        /// <summary>
        /// Efficiently checks if a manga exists by file hash or file path
        /// </summary>
        /// <param name="fileHash">The file hash to check</param>
        /// <param name="filePath">Optional file path to check</param>
        /// <param name="matchBoth">If true, requires both hash AND path to match. If false, matches if either hash OR path matches.</param>
        /// <returns>A tuple containing (exists, mangaId)</returns>
        public async Task<(bool exists, int? mangaId)> ExistsByHashOrPathAsync(string fileHash, string? filePath = null, bool matchBoth = false)
        {
            try
            {
                _logger.LogDebug("Checking if manga exists with hash: {FileHash} or path: {FilePath}, matchBoth: {MatchBoth}",
                    fileHash, filePath, matchBoth);

                // Try cache first
                var cacheKey = $"{MANGA_FILEHASH_PREFIX}{fileHash}_{filePath?.GetHashCode()}_{matchBoth}";
                var cachedResult = await _cacheService.GetFromCacheAsync<(bool, int?)>(cacheKey);

                // Check if cache returned a result (not default tuple)
                if (cachedResult != default)
                {
                    _logger.LogDebug("Manga existence check from cache: {Exists} with ID: {MangaId}",
                        cachedResult.Item1, cachedResult.Item2);
                    return cachedResult;
                }

                // Query database efficiently - only select what we need
                var query = await _dbQuery.QueryAsync();
                query = query.AsNoTracking();

                // Build query based on provided parameters
                if (!string.IsNullOrEmpty(filePath))
                {
                    if (matchBoth)
                    {
                        // Check both hash AND path - require both to match
                        var result = await query
                            .Where(m => m.FileHash == fileHash && m.FilePath == filePath)
                            .Select(m => new { m.MangaId })
                            .FirstOrDefaultAsync();

                        var exists = result != null;
                        var id = exists ? result?.MangaId : (int?)null;

                        // Cache the result
                        await _cacheService.AddToCacheAsync(cacheKey, (exists, id), DefaultCacheTTL);

                        return (exists, id);
                    }
                    else
                    {
                        // Check both hash OR path - either can match
                        var result = await query
                            .Where(m => m.FileHash == fileHash || m.FilePath == filePath)
                            .Select(m => new { m.MangaId })
                            .FirstOrDefaultAsync();

                        var exists = result != null;
                        var id = exists ? result?.MangaId : (int?)null;

                        // Cache the result
                        await _cacheService.AddToCacheAsync(cacheKey, (exists, id), DefaultCacheTTL);

                        return (exists, id);
                    }
                }
                else
                {
                    // Check only hash
                    var result = await query
                        .Where(m => m.FileHash == fileHash)
                        .Select(m => new { m.MangaId })
                        .FirstOrDefaultAsync();

                    var exists = result != null;
                    var id = exists ? result?.MangaId : (int?)null;

                    // Cache the result
                    await _cacheService.AddToCacheAsync(cacheKey, (exists, id), DefaultCacheTTL);

                    return (exists, id);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking if manga exists with hash: {FileHash} or path: {FilePath}",
                    fileHash, filePath);
                return (false, null);
            }
        }

        public async Task<MangaExistenceInfo?> FindExistingMangaInfoAsync(string fileHash, string filePath)
        {
            try
            {
                // Use a stable cache key - for path-only lookups (dummy hash), use path only
                // This avoids cache key pollution from the dummy hash constant
                bool isPathOnlyLookup = fileHash == "dummy_hash_for_path_lookup";
                var cacheKey = isPathOnlyLookup
                    ? $"manga_exists_path:{filePath}"  // Simple, stable key for path lookups
                    : $"manga_exists:{fileHash}:{filePath}";  // Include hash for real hash lookups

                var cached = await _cacheService.GetFromCacheAsync<MangaExistenceInfo>(cacheKey);

                if (cached != null)
                {
                    // Check for our "not found" sentinel value
                    if (cached.MangaId == -1)
                    {
                        _logger.LogDebug("Manga not found (cached) for {FilePath}", filePath);
                        return null;
                    }
                    _logger.LogDebug("Manga existence info from cache for {FilePath}", filePath);
                    return cached;
                }

                // Optimization: Split the OR query into two separate, efficient lookups
                // 1. Try to find by FilePath (fastest, most common case, uses specific index)
                var query = await _dbQuery.QueryAsync();
                var match = await query.AsNoTracking()
                    .Where(m => m.FilePath == filePath)
                    .Select(m => new
                    {
                        m.MangaId,
                        m.FilePath,
                        m.FileHash,
                        m.ThumbnailPath,
                        m.CategoryId,
                        m.FileSize,
                        m.LastModified
                    })
                    .FirstOrDefaultAsync();
                
                // 2. If not found by path, try to find by FileHash (moved file, uses specific index)
                if (match == null)
                {
                    match = await query.AsNoTracking()
                        .Where(m => m.FileHash == fileHash)
                        .Select(m => new
                        {
                            m.MangaId,
                            m.FilePath,
                            m.FileHash,
                            m.ThumbnailPath,
                            m.CategoryId,
                            m.FileSize,
                            m.LastModified
                        })
                        .FirstOrDefaultAsync();
                }

                if (match == null)
                {
                    // Cache the "not found" result to avoid repeated DB queries
                    var notFoundSentinel = new MangaExistenceInfo { MangaId = -1, Reason = MangaExistenceReason.NotFound };
                    await _cacheService.AddToCacheAsync(cacheKey, notFoundSentinel, DefaultCacheTTL);
                    return null;
                }

                MangaExistenceReason reason;
                if (match.FileHash == fileHash && match.FilePath == filePath)
                    reason = MangaExistenceReason.ExactMatch;
                else if (match.FilePath == filePath)
                    reason = MangaExistenceReason.SamePathDifferentHash;
                else
                    reason = MangaExistenceReason.SameHashDifferentPath;

                var info = new MangaExistenceInfo
                {
                    MangaId = match.MangaId,
                    ExistingFilePath = match.FilePath ?? string.Empty,
                    ExistingFileHash = match.FileHash ?? string.Empty,
                    ThumbnailPath = match.ThumbnailPath,
                    CategoryId = match.CategoryId,
                    ExistingFileSize = match.FileSize,
                    ExistingLastModified = match.LastModified,
                    Reason = reason
                };

                // Cache the result
                await _cacheService.AddToCacheAsync(cacheKey, info, DefaultCacheTTL);

                return info;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding existing manga info for hash {FileHash} or path {FilePath}", fileHash, filePath);
                return null;
            }
        }

        #endregion

        #region Command Operations

        public async Task<Manga> CreateAsync(Manga manga)
        {
            try
            {
                _logger.LogInformation("Creating new manga: {Title}", manga.Title);

                // Set default values for new manga
                manga.DateAdded = DateTime.UtcNow;
                manga.DateUpdated = DateTime.UtcNow;
                manga.ViewCount = 0;
                manga.SearchCount = 0;



                // Store and remove relations to handle them separately
                var relations = StoreAndRemoveRelations(manga);

                // Add the manga to the database
                await _dbQuery.AddAsync(manga);

                // Add relations back
                await _relationshipHandler.ProcessAllRelationshipsAsync(manga, new MangaRelations
                {
                    MangaTags = relations.MangaTags,
                    MangaAuthors = relations.MangaAuthors,
                    MangaArtists = relations.MangaArtists,
                    MangaEvents = relations.MangaEvents,
                    MangaGroups = relations.MangaGroups,
                    MangaSeries = relations.MangaSeries,
                    MangaMagazines = relations.MangaMagazines
                });

                // Invalidate relevant cache entries
                await InvalidateCacheForMangaAsync(manga.MangaId);

                _logger.LogInformation("Created new manga with ID: {MangaId}", manga.MangaId);
                return manga;
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                // Duplicate FilePath - fetch and return the existing manga instead
                _logger.LogWarning("Duplicate FilePath detected for '{FilePath}'. Fetching existing manga.", manga.FilePath);

                if (!string.IsNullOrEmpty(manga.FilePath))
                {
                    using var context = await _dbQuery.CreateContextAsync();
                    var existingManga = await context.Mangas
                        .SingleOrDefaultAsync(m => m.FilePath == manga.FilePath);

                    if (existingManga != null)
                    {
                        _logger.LogInformation("Returning existing manga (ID: {MangaId}) for FilePath: {FilePath}",
                            existingManga.MangaId, manga.FilePath);
                        return existingManga;
                    }
                }

                throw; // Re-throw if we couldn't find the existing manga
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while creating manga: {Title}", manga.Title);
                throw;
            }
        }

        /// <summary>
        /// Checks if a DbUpdateException is caused by a unique constraint violation.
        /// </summary>
        private static bool IsUniqueConstraintViolation(DbUpdateException ex)
        {
            // PostgreSQL unique constraint violation error code is 23505
            return ex.InnerException is Npgsql.PostgresException pgEx && pgEx.SqlState == "23505";
        }

        public async Task UpdateAsync(Manga manga)
        {
            try
            {
                _logger.LogInformation("Updating manga with ID: {MangaId}", manga.MangaId);

                // Update the DateUpdated property
                manga.DateUpdated = DateTime.UtcNow;

                // Debug: Log thumbnail path before update
                _logger.LogInformation("UpdateAsync for MangaID: {MangaId}, ThumbnailPath: '{ThumbnailPath}'",
                    manga.MangaId, manga.ThumbnailPath ?? "NULL");

                // Store and remove relations to handle them separately
                var relations = StoreAndRemoveRelations(manga);

                // Update the manga in the database
                await _dbQuery.UpdateAsync(manga);

                // Update relations
                await _relationshipHandler.ProcessAllRelationshipsAsync(manga, new MangaRelations
                {
                    MangaTags = relations.MangaTags,
                    MangaAuthors = relations.MangaAuthors,
                    MangaArtists = relations.MangaArtists,
                    MangaEvents = relations.MangaEvents,
                    MangaGroups = relations.MangaGroups,
                    MangaSeries = relations.MangaSeries,
                    MangaMagazines = relations.MangaMagazines
                });

                // Invalidate relevant cache entries
                await InvalidateCacheForMangaAsync(manga.MangaId);

                // Also invalidate the file path cache
                if (!string.IsNullOrEmpty(manga.FilePath))
                {
                    var filePathCacheKey = $"manga:filepath:{manga.FilePath.GetHashCode()}";
                    await _cacheService.InvalidateCachePatternAsync(filePathCacheKey);
                    _logger.LogDebug("Invalidated file path cache for manga: {FilePath}", manga.FilePath);
                }

                _logger.LogInformation("Updated manga with ID: {MangaId}", manga.MangaId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while updating manga with ID: {MangaId}", manga.MangaId);
                throw;
            }
        }

        /// <summary>
        /// Updates ONLY the thumbnail-related fields for a manga using raw SQL.
        /// This bypasses EF navigation property complexity that can cause update issues.
        /// </summary>
        public async Task<bool> UpdateThumbnailAsync(int mangaId, string? thumbnailPath, DateTimeOffset? thumbnailLastModified = null)
        {
            try
            {
                _logger.LogInformation("UpdateThumbnailAsync: Updating thumbnail for MangaID: {MangaId}, Path: '{ThumbnailPath}'",
                    mangaId, thumbnailPath ?? "NULL");

                using var context = await _dbQuery.CreateContextAsync();

                var lastModified = thumbnailLastModified ?? DateTimeOffset.UtcNow;
                var dateUpdated = DateTime.UtcNow;

                // Use raw SQL to update only the thumbnail fields
                var rowsAffected = await context.Database.ExecuteSqlRawAsync(
                    @"UPDATE ""Mangas"" 
                      SET ""ThumbnailPath"" = {0}, 
                          ""ThumbnailLastModified"" = {1},
                          ""DateUpdated"" = {2}
                      WHERE ""MangaId"" = {3}",
                    thumbnailPath ?? (object)DBNull.Value, (object?)lastModified ?? DBNull.Value, dateUpdated, mangaId);

                _logger.LogInformation("UpdateThumbnailAsync: Updated {RowsAffected} rows for MangaID: {MangaId}", rowsAffected, mangaId);

                if (rowsAffected > 0)
                {
                    // Invalidate cache for this manga
                    await InvalidateCacheForMangaAsync(mangaId);
                }

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating thumbnail for MangaID: {MangaId}", mangaId);
                throw;
            }
        }

        public async Task DeleteAsync(int id)
        {
            try
            {
                _logger.LogInformation("Deleting manga with ID {Id}", id);

                using var context = await _dbQuery.CreateContextAsync();
                var manga = await context.Mangas.FindAsync(id);

                if (manga == null)
                {
                    _logger.LogWarning("Manga with ID {Id} not found for deletion", id);
                    throw new KeyNotFoundException($"Manga with ID {id} not found");
                }

                context.Mangas.Remove(manga);
                await context.SaveChangesAsync();

                // Invalidate cache for this manga
                await InvalidateCacheForMangaAsync(id);

                _logger.LogInformation("Manga with ID {Id} deleted successfully", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while deleting manga with ID {Id}", id);
                throw;
            }
        }

        public async Task<Manga> UpdateMangaInfoAsync(int id, MangaInfo info)
        {
            try
            {
                _logger.LogInformation("Updating manga info for ID {Id}", id);

                using var context = await _dbQuery.CreateContextAsync();
                var manga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .ThenInclude(mt => mt.Tag)
                    .SingleOrDefaultAsync(m => m.MangaId == id);

                if (manga == null)
                {
                    _logger.LogWarning("Manga with ID {Id} not found for updating info", id);
                    throw new KeyNotFoundException($"Manga with ID {id} not found");
                }

                // Update basic properties if provided
                if (!string.IsNullOrEmpty(info.Title))
                {
                    manga.Title = info.Title;
                }

                if (!string.IsNullOrEmpty(info.Description))
                {
                    manga.Description = info.Description;
                }

                // Update other properties from the Manga object if provided
                if (info.Manga != null)
                {
                    // Update non-null properties
                    if (!string.IsNullOrEmpty(info.Manga.Publisher))
                    {
                        manga.Publisher = info.Manga.Publisher;
                    }

                    if (info.Manga.PublicationDate.HasValue)
                    {
                        manga.PublicationDate = info.Manga.PublicationDate;
                    }

                    if (!string.IsNullOrEmpty(info.Manga.Language))
                    {
                        manga.Language = info.Manga.Language;
                    }

                    if (!string.IsNullOrEmpty(info.Manga.Status))
                    {
                        manga.Status = info.Manga.Status;
                    }

                    if (!string.IsNullOrEmpty(info.Manga.Source))
                        manga.Source = info.Manga.Source;

                    if (!string.IsNullOrEmpty(info.Manga.SourceUrl))
                        manga.SourceUrl = info.Manga.SourceUrl;

                    if (!string.IsNullOrEmpty(info.Manga.ExternalUrl))
                        manga.ExternalUrl = info.Manga.ExternalUrl;

                    if (info.Manga.Parodies != null && info.Manga.Parodies.Count > 0)
                        manga.Parodies = info.Manga.Parodies;

                    if (info.Manga.Characters != null && info.Manga.Characters.Count > 0)
                        manga.Characters = info.Manga.Characters;

                    if (info.Manga.Locations != null && info.Manga.Locations.Count > 0)
                        manga.Locations = info.Manga.Locations;
                }

                // Update tags if provided
                if (info.TagNames != null && info.TagNames.Count > 0)
                {
                    // Get existing tags (formatted as Prefix:Name or just Name)
                    var existingTags = manga.MangaTags.Select(mt =>
                        string.IsNullOrEmpty(mt.Tag?.Prefix)
                            ? mt.Tag?.TagName ?? ""
                            : $"{mt.Tag.Prefix}:{mt.Tag.TagName}").ToList();

                    // Find tags to add (comparing full formatted strings)
                    var tagsToAdd = info.TagNames.Where(t => !existingTags.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();

                    // Find tags to remove
                    // We need to compare the formatted existing tag against the new list
                    var tagsToRemove = manga.MangaTags
                        .Where(mt =>
                        {
                            var tagName = string.IsNullOrEmpty(mt.Tag?.Prefix)
                                ? mt.Tag?.TagName ?? ""
                                : $"{mt.Tag.Prefix}:{mt.Tag.TagName}";
                            return !info.TagNames.Contains(tagName, StringComparer.OrdinalIgnoreCase);
                        })
                        .ToList();

                    // Remove tags - remove directly from context.MangaTags instead of the navigation property
                    if (tagsToRemove.Count > 0)
                    {
                        context.MangaTags.RemoveRange(tagsToRemove);
                        await context.SaveChangesAsync();

                        // Refresh manga with updated tag collection
                        await context.Entry(manga).ReloadAsync();
                        await context.Entry(manga).Collection("MangaTags").LoadAsync();
                        foreach (var mangaTag in manga.MangaTags)
                        {
                            await context.Entry(mangaTag).Reference("Tag").LoadAsync();
                        }
                    }

                    // Add new tags
                    foreach (var rawTagName in tagsToAdd)
                    {
                        string? prefix = null;
                        string name = rawTagName;

                        if (rawTagName.Contains(':'))
                        {
                            var parts = rawTagName.Split(':', 2);
                            if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
                            {
                                prefix = parts[0].Trim();
                                name = parts[1].Trim();
                            }
                        }

                        // Find or create tag
                        var tag = await context.Tags.SingleOrDefaultAsync(t => t.TagName == name && t.Prefix == prefix);
                        if (tag == null)
                        {
                            tag = new Tag { TagName = name, Prefix = prefix };
                            context.Tags.Add(tag);
                            await context.SaveChangesAsync(); // Save to get the tag ID
                        }

                        // Add relationship
                        context.MangaTags.Add(new MangaTag
                        {
                            MangaId = manga.MangaId,
                            TagId = tag.TagId
                        });
                    }
                }

                manga.DateUpdated = DateTime.UtcNow;
                await context.SaveChangesAsync();

                // Invalidate cache for this manga
                await InvalidateCacheForMangaAsync(id);

                _logger.LogInformation("Manga info for ID {Id} updated successfully", id);
                return manga;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while updating manga info for ID {Id}", id);
                throw;
            }
        }

        public async Task AddTagAsync(int mangaId, int tagId)
        {
            await AddTagsAsync(mangaId, new[] { tagId });
        }

        public async Task RemoveTagAsync(int mangaId, int tagId)
        {
            await RemoveTagsAsync(mangaId, new[] { tagId });
        }

        public async Task AddTagsAsync(int mangaId, IEnumerable<int> tagIds)
        {
            try
            {
                var tagIdList = tagIds.Distinct().ToList();
                if (tagIdList.Count == 0) return;

                // Use Entity Framework Core
                using var context = await _dbQuery.CreateContextAsync();

                // Validation: Check manga exists
                var mangaExists = await context.Mangas.AnyAsync(m => m.MangaId == mangaId);
                if (!mangaExists) throw new KeyNotFoundException($"Manga with ID {mangaId} not found");

                // Validation: Check tags exist (optional but good for data integrity)
                // Performance trade-off: verify all tags exist vs trust caller
                var existingTagsCount = await context.Tags.CountAsync(t => tagIdList.Contains(t.TagId));
                if (existingTagsCount != tagIdList.Count)
                {
                    _logger.LogWarning("Attempted to add non-existent tags to manga {MangaId}", mangaId);
                    // Continue anyway, but only with valid tags if we were strict
                }

                // Check existing relationships in one query
                var existingTagIds = await context.MangaTags
                    .Where(mt => mt.MangaId == mangaId && tagIdList.Contains(mt.TagId))
                    .Select(mt => mt.TagId)
                    .ToListAsync();

                // Determine tags to add
                var tagsToAdd = tagIdList.Except(existingTagIds).ToList();

                if (tagsToAdd.Count > 0)
                {
                    var newRelations = tagsToAdd.Select(tagId => new MangaTag
                    {
                        MangaId = mangaId,
                        TagId = tagId
                    });

                    context.MangaTags.AddRange(newRelations);
                    await context.SaveChangesAsync();

                    // Invalidate relevant cache entries
                    await InvalidateCacheForMangaAsync(mangaId);
                    _logger.LogInformation("Added {Count} tags to manga {MangaId}", tagsToAdd.Count, mangaId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while adding tags to manga {MangaId}", mangaId);
                throw;
            }
        }

        public async Task AddTagsByNameAsync(int mangaId, IEnumerable<string> tagNames)
        {
            var nameList = tagNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (nameList.Count == 0) return;

            try
            {
                using var context = await _dbQuery.CreateContextAsync();

                var manga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .ThenInclude(mt => mt.Tag)
                    .SingleOrDefaultAsync(m => m.MangaId == mangaId);

                if (manga == null) return;

                var existingFormatted = manga.MangaTags.Select(mt =>
                    string.IsNullOrEmpty(mt.Tag?.Prefix)
                        ? mt.Tag?.TagName ?? ""
                        : $"{mt.Tag.Prefix}:{mt.Tag.TagName}").ToList();

                var toAdd = nameList.Where(t => !existingFormatted.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();

                foreach (var rawTagName in toAdd)
                {
                    string? prefix = null;
                    string name = rawTagName;

                    if (rawTagName.Contains(':'))
                    {
                        var parts = rawTagName.Split(':', 2);
                        if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
                        {
                            prefix = parts[0].Trim();
                            name = parts[1].Trim();
                        }
                    }

                    var tag = await context.Tags.SingleOrDefaultAsync(t => t.TagName == name && t.Prefix == prefix);
                    if (tag == null)
                    {
                        tag = new Tag { TagName = name, Prefix = prefix };
                        context.Tags.Add(tag);
                        await context.SaveChangesAsync();
                    }

                    context.MangaTags.Add(new MangaTag { MangaId = manga.MangaId, TagId = tag.TagId });
                }

                if (toAdd.Count > 0)
                {
                    await context.SaveChangesAsync();
                    await InvalidateCacheForMangaAsync(mangaId);
                    _logger.LogInformation("Added {Count} tags (additive) to manga {MangaId}", toAdd.Count, mangaId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while adding tags by name to manga {MangaId}", mangaId);
                throw;
            }
        }

        public async Task RemoveTagsAsync(int mangaId, IEnumerable<int> tagIds)
        {
            try
            {
                var tagIdList = tagIds.Distinct().ToList();
                if (tagIdList.Count == 0) return;

                using var context = await _dbQuery.CreateContextAsync();

                // Find existing relationships to remove
                var relationsToRemove = await context.MangaTags
                    .Where(mt => mt.MangaId == mangaId && tagIdList.Contains(mt.TagId))
                    .ToListAsync();

                if (relationsToRemove.Count > 0)
                {
                    context.MangaTags.RemoveRange(relationsToRemove);
                    await context.SaveChangesAsync();

                    // Invalidate relevant cache entries
                    await InvalidateCacheForMangaAsync(mangaId);
                    _logger.LogInformation("Removed {Count} tags from manga {MangaId}", relationsToRemove.Count, mangaId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while removing tags from manga {MangaId}", mangaId);
                throw;
            }
        }

        public async Task BulkUpdateRatingsAsync(IDictionary<int, int> mangaRatings)
        {
            if (mangaRatings.Count == 0) return;

            using var transaction = await _dbQuery.BeginTransactionAsync();
            try
            {
                // Build a single UPDATE with CASE statement to avoid N+1 queries
                var sb = new System.Text.StringBuilder();
                sb.Append("UPDATE \"Mangas\" SET \"Rating\" = CASE \"MangaId\" ");
                var parameters = new List<NpgsqlParameter>();
                var ids = new List<int>();
                var index = 0;

                foreach (var rating in mangaRatings)
                {
                    sb.Append($"WHEN @id{index} THEN @rating{index} ");
                    parameters.Add(new NpgsqlParameter($"@id{index}", rating.Key));
                    parameters.Add(new NpgsqlParameter($"@rating{index}", rating.Value));
                    ids.Add(rating.Key);
                    index++;
                }

                sb.Append("END, \"DateUpdated\" = @dateUpdated WHERE \"MangaId\" = ANY(@mangaIds)");
                parameters.Add(new NpgsqlParameter("@dateUpdated", DateTimeOffset.UtcNow));
                parameters.Add(new NpgsqlParameter("@mangaIds", ids.ToArray()));

                await _dbQuery.ExecuteSqlRawAsync<int>(sb.ToString(), parameters.ToArray());

                await transaction.CommitAsync();
                await _cacheService.InvalidateCacheAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Error occurred while bulk updating manga ratings");
                throw;
            }
        }

        public async Task BulkUpdateStatusesAsync(IDictionary<int, string> mangaStatuses)
        {
            if (mangaStatuses.Count == 0) return;

            using var transaction = await _dbQuery.BeginTransactionAsync();
            try
            {
                // Build a single UPDATE with CASE statement to avoid N+1 queries
                var sb = new System.Text.StringBuilder();
                sb.Append("UPDATE \"Mangas\" SET \"Status\" = CASE \"MangaId\" ");
                var parameters = new List<NpgsqlParameter>();
                var ids = new List<int>();
                var index = 0;

                foreach (var status in mangaStatuses)
                {
                    sb.Append($"WHEN @id{index} THEN @status{index} ");
                    parameters.Add(new NpgsqlParameter($"@id{index}", status.Key));
                    parameters.Add(new NpgsqlParameter($"@status{index}", status.Value));
                    ids.Add(status.Key);
                    index++;
                }

                sb.Append("END, \"DateUpdated\" = @dateUpdated WHERE \"MangaId\" = ANY(@mangaIds)");
                parameters.Add(new NpgsqlParameter("@dateUpdated", DateTimeOffset.UtcNow));
                parameters.Add(new NpgsqlParameter("@mangaIds", ids.ToArray()));

                await _dbQuery.ExecuteSqlRawAsync<int>(sb.ToString(), parameters.ToArray());

                await transaction.CommitAsync();
                await _cacheService.InvalidateCacheAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Error occurred while bulk updating manga statuses");
                throw;
            }
        }

        public async Task UpdateSearchCountsAsync(IEnumerable<int> mangaIds)
        {
            using var transaction = await _dbQuery.BeginTransactionAsync();
            try
            {
                // Use raw SQL to update search counts in bulk
                await _dbQuery.ExecuteSqlRawAsync<int>(
                    @"UPDATE ""Mangas"" 
                      SET ""SearchCount"" = ""SearchCount"" + 1,
                          ""LastSearched"" = @dateUpdated
                      WHERE ""MangaId"" = ANY(@mangaIds)",
                    new NpgsqlParameter("@mangaIds", mangaIds.ToArray()),
                    new NpgsqlParameter("@dateUpdated", DateTimeOffset.UtcNow)
                );

                await transaction.CommitAsync();
                await _cacheService.InvalidateCacheAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Error occurred while updating manga search counts");
                throw;
            }
        }

        #endregion

        #region Batch Operations

        public async Task BulkCreateAsync(IEnumerable<(Manga Manga, MangaRelations Relations)> batch)
        {
            try
            {
                var batchList = batch.ToList();
                _logger.LogInformation("Bulk creating {Count} manga entries", batchList.Count);

                var now = DateTime.UtcNow;
                var mangasToAdd = new List<Manga>();

                // Prepare manga entities
                foreach (var item in batchList)
                {
                    var manga = item.Manga;
                    manga.DateAdded = now;
                    manga.DateUpdated = now;
                    manga.ViewCount = 0;
                    manga.SearchCount = 0;

                    // Ensure navigation properties that are handled separately are null
                    // to prevent EF from trying to insert them automatically
                    manga.MangaTags = null!;
                    manga.MangaAuthors = null!;
                    manga.MangaArtists = null!;
                    manga.MangaEvents = null!;
                    manga.MangaGroups = null!;
                    manga.MangaSeries = null!;
                    manga.MangaMagazines = null!;

                    mangasToAdd.Add(manga);
                }

                // Add manga entities in bulk
                await _dbQuery.AddRangeAsync(mangasToAdd);

                // Process relationships in bulk
                await _relationshipHandler.ProcessBulkRelationshipsAsync(batchList);

                // Invalidate all manga cache to reflect new entries
                await _cacheService.InvalidateCacheAsync();

                _logger.LogInformation("Completed bulk creation of {Count} manga entries", batchList.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during bulk manga creation");
                throw;
            }
        }

        public async Task BulkUpdateAsync(IEnumerable<Manga> mangas)
        {
            try
            {
                _logger.LogInformation("Bulk updating {Count} manga entries", mangas.Count());

                var mangaList = mangas.ToList();
                var now = DateTime.UtcNow;

                // Update DateUpdated for all manga
                foreach (var manga in mangaList)
                {
                    manga.DateUpdated = now;
                }

                // Process in batches to avoid memory issues
                for (int i = 0; i < mangaList.Count; i += DefaultBatchSize)
                {
                    var batch = mangaList.Skip(i).Take(DefaultBatchSize).ToList();

                    // Store relations for each manga in the batch
                    var batchRelations = new Dictionary<int, MangaRelations>();
                    foreach (var manga in batch)
                    {
                        batchRelations[manga.MangaId] = StoreAndRemoveRelations(manga);
                    }

                    // Update the batch in the database
                    await _dbQuery.UpdateRangeAsync(batch);

                    // Update relations for each manga
                    foreach (var manga in batch)
                    {
                        if (batchRelations.TryGetValue(manga.MangaId, out var relations))
                        {
                            var tempManga = new Manga { MangaId = manga.MangaId };
                            await _relationshipHandler.ProcessAllRelationshipsAsync(tempManga, new MangaRelations
                            {
                                MangaTags = relations.MangaTags,
                                MangaAuthors = relations.MangaAuthors,
                                MangaArtists = relations.MangaArtists,
                                MangaEvents = relations.MangaEvents,
                                MangaGroups = relations.MangaGroups,
                                MangaSeries = relations.MangaSeries,
                                MangaMagazines = relations.MangaMagazines
                            });
                        }

                        // Invalidate cache for this manga
                        await InvalidateCacheForMangaAsync(manga.MangaId);
                    }

                    _logger.LogInformation("Updated batch of {Count} manga entries", batch.Count);
                }

                // Invalidate the all manga cache
                await _cacheService.InvalidateCacheAsync();

                _logger.LogInformation("Completed bulk update of {Count} manga entries", mangaList.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during bulk manga update");
                throw;
            }
        }

        #endregion

        #region Helper Methods

        private async Task<List<int>> GetAllCategoryIdsInHierarchyAsync(IEnumerable<int> rootIds)
        {
            using var context = await _dbQuery.CreateContextAsync();
            var rootIdSet = rootIds.ToHashSet();

            // Load all categories once instead of querying per hierarchy level
            var allCategories = await context.Categories
                .AsNoTracking()
                .Select(c => new { c.CategoryId, c.ParentCategoryId })
                .ToListAsync();

            // Build parent->children lookup for O(1) traversal
            var childrenLookup = allCategories
                .Where(c => c.ParentCategoryId.HasValue)
                .ToLookup(c => c.ParentCategoryId!.Value, c => c.CategoryId);

            // BFS traversal in memory - no more DB queries
            var allIds = new HashSet<int>(rootIdSet);
            var queue = new Queue<int>(rootIdSet);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var childId in childrenLookup[current])
                {
                    if (allIds.Add(childId))
                    {
                        queue.Enqueue(childId);
                    }
                }
            }

            return [.. allIds];
        }

        private static IQueryable<Manga> IncludeAllNavigationProperties(IQueryable<Manga> query)
        {
            return query
                .Include(m => m.MangaTags).ThenInclude(mt => mt.Tag)
                .Include(m => m.MangaAuthors).ThenInclude(ma => ma.Author)
                .Include(m => m.MangaArtists).ThenInclude(ma => ma.Artist)
                .Include(m => m.MangaEvents).ThenInclude(me => me.Event)
                .Include(m => m.MangaGroups).ThenInclude(mg => mg.Group)
                .Include(m => m.MangaSeries).ThenInclude(ms => ms.Series)
                .Include(m => m.MangaMagazines).ThenInclude(mm => mm.Magazine)
                .Include(m => m.MangaPages)
                .AsSplitQuery(); // Split into multiple queries instead of one massive JOIN
        }

        private static IQueryable<Manga> IncludeNavigationProperties(IQueryable<Manga> query)
        {
            return query
                .Include(m => m.MangaTags).ThenInclude(mt => mt.Tag)
                .Include(m => m.MangaAuthors).ThenInclude(ma => ma.Author)
                .Include(m => m.MangaSeries).ThenInclude(ms => ms.Series)
                .AsSplitQuery(); // Split into multiple queries instead of one massive JOIN
        }

        private static MangaRelations StoreAndRemoveRelations(Manga manga)
        {
            var relations = new MangaRelations
            {
                MangaTags = manga.MangaTags?.ToList(),
                MangaAuthors = manga.MangaAuthors?.ToList(),
                MangaArtists = manga.MangaArtists?.ToList(),
                MangaEvents = manga.MangaEvents?.ToList(),
                MangaGroups = manga.MangaGroups?.ToList(),
                MangaSeries = manga.MangaSeries?.ToList(),
                MangaMagazines = manga.MangaMagazines?.ToList()
            };

            manga.MangaTags = null!;
            manga.MangaAuthors = null!;
            manga.MangaArtists = null!;
            manga.MangaEvents = null!;
            manga.MangaGroups = null!;
            manga.MangaSeries = null!;
            manga.MangaMagazines = null!;

            return relations;
        }

        private async Task InvalidateCacheForMangaAsync(int mangaId)
        {
            // Explicitly remove exact keys to avoid pattern matching issues across service restarts
            // The DistributedCache does not support pattern invalidation natively, and local tracking is lost on restart
            await _cacheService.RemoveAsync($"{MANGA_ID_PREFIX}{mangaId}");
            await _cacheService.RemoveAsync($"{MANGA_ID_DETAILS_PREFIX}{mangaId}");

            // Invalidate all manga lists as they might contain this manga
            // This still relies on pattern but lists are less critical for instantaneous consistency than details
            await _cacheService.InvalidateCachePatternAsync(MANGA_ALL_PREFIX);

            // Log the invalidation
            _logger.LogDebug("Invalidated cache for manga ID: {MangaId}", mangaId);
        }

        private async Task InvalidateCacheForTagAsync(int tagId)
        {
            // Invalidate tag-specific caches
            await _cacheService.InvalidateCachePatternAsync($"{MANGA_TAG_PREFIX}{tagId}");
            await _cacheService.InvalidateCachePatternAsync($"{MANGA_TAG_DETAILS_PREFIX}{tagId}");

            // Log the invalidation
            _logger.LogDebug("Invalidated cache for tag ID: {TagId}", tagId);
        }

        private async Task InvalidateCacheForAuthorAsync(int authorId)
        {
            // Invalidate author-specific caches
            await _cacheService.InvalidateCachePatternAsync($"{MANGA_AUTHOR_PREFIX}{authorId}");
            await _cacheService.InvalidateCachePatternAsync($"{MANGA_AUTHOR_DETAILS_PREFIX}{authorId}");

            // Log the invalidation
            _logger.LogDebug("Invalidated cache for author ID: {AuthorId}", authorId);
        }

        private async Task InvalidateCacheForSeriesAsync(int seriesId)
        {
            // Invalidate series-specific caches
            await _cacheService.InvalidateCachePatternAsync($"{MANGA_SERIES_PREFIX}{seriesId}");
            await _cacheService.InvalidateCachePatternAsync($"{MANGA_SERIES_DETAILS_PREFIX}{seriesId}");

            // Log the invalidation
            _logger.LogDebug("Invalidated cache for series ID: {SeriesId}", seriesId);
        }

        private async Task InvalidateSearchCacheAsync(string searchTerm)
        {
            // Invalidate search-specific caches
            if (!string.IsNullOrEmpty(searchTerm))
            {
                await _cacheService.InvalidateCachePatternAsync($"{MANGA_SEARCH_PREFIX}{searchTerm}");
            }

            // Log the invalidation
            _logger.LogDebug("Invalidated search cache for term: {SearchTerm}", searchTerm ?? "all");
        }

        private async Task InvalidateFileHashCacheAsync(string fileHash)
        {
            // Invalidate file hash-specific caches
            if (!string.IsNullOrEmpty(fileHash))
            {
                await _cacheService.InvalidateCachePatternAsync($"{MANGA_FILEHASH_PREFIX}{fileHash}");
            }

            // Log the invalidation
            _logger.LogDebug("Invalidated file hash cache for: {FileHash}", fileHash ?? "all");
        }

        public async Task IncrementViewCountAsync(int id)
        {
            using var context = await _dbQuery.CreateContextAsync();
            var manga = await context.Mangas.FindAsync(id);
            if (manga != null)
            {
                manga.ViewCount++;
                manga.LastViewed = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
                await _cacheService.InvalidateCachePatternAsync($"{MANGA_ID_PREFIX}{id}");
                await _cacheService.InvalidateCachePatternAsync($"{MANGA_ID_DETAILS_PREFIX}{id}");
            }
        }

        public async Task<double> AddOrUpdateRatingAsync(int mangaId, string userId, int ratingValue)
        {
            using var context = await _dbQuery.CreateContextAsync();
            var strategy = context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await context.Database.BeginTransactionAsync();
                try
                {
                    var existingRating = await context.UserMangaRatings
                        .SingleOrDefaultAsync(r => r.MangaId == mangaId && r.UserId == userId);

                    if (existingRating != null)
                    {
                        existingRating.RatingValue = ratingValue;
                        existingRating.CreatedAt = DateTimeOffset.UtcNow;
                        context.UserMangaRatings.Update(existingRating);
                    }
                    else
                    {
                        var newRating = new UserMangaRating
                        {
                            MangaId = mangaId,
                            UserId = userId,
                            RatingValue = ratingValue
                        };
                        await context.UserMangaRatings.AddAsync(newRating);
                    }

                    await context.SaveChangesAsync();

                    // Calculate new average
                    var average = await context.UserMangaRatings
                        .Where(r => r.MangaId == mangaId)
                        .AverageAsync(r => r.RatingValue);

                    // Round to nearest int for the Manga.Rating property (since it's int?)
                    // Or we could change Manga.Rating to double? For now, we cast to int as per current model.
                    var manga = await context.Mangas.FindAsync(mangaId);
                    if (manga != null)
                    {
                        manga.Rating = (int)Math.Round(average);
                        await context.SaveChangesAsync();

                        await transaction.CommitAsync();

                        // Invalidate caches
                        await _cacheService.RemoveAsync($"{MANGA_ID_PREFIX}{mangaId}");
                        await _cacheService.RemoveAsync($"{MANGA_ID_DETAILS_PREFIX}{mangaId}");

                        return average;
                    }

                    await transaction.CommitAsync();
                    return average;
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });
        }

        public async Task<int?> GetUserRatingAsync(int mangaId, string userId)
        {
            using var context = await _dbQuery.CreateContextAsync();
            var rating = await context.UserMangaRatings
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.MangaId == mangaId && r.UserId == userId);

            return rating?.RatingValue;
        }

        public async Task IncrementSearchCountAsync(int id)
        {
            using var context = await _dbQuery.CreateContextAsync();
            var manga = await context.Mangas.FindAsync(id);
            if (manga != null)
            {
                manga.SearchCount++;
                manga.LastSearched = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
                await _cacheService.RemoveAsync($"{MANGA_ID_PREFIX}{id}");
                await _cacheService.RemoveAsync($"{MANGA_ID_DETAILS_PREFIX}{id}");
            }
        }

        #endregion
    }


}