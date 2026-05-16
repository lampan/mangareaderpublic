using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using MangaReaderAPI.Data.Messaging.Contracts;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MangaReaderAPI.Services.Interfaces;
using System.Globalization;
using MangaReaderAPI.Utils;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for managing manga resources
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class MangaController : ControllerBase
    {
        private readonly IMangaRepository _mangaRepository;
        private readonly IMangaPageService _mangaPageService;
        private readonly IPublishEndpoint _publishEndpoint;
        private readonly IPendingJobService _pendingJobService;
        private readonly IMangaApiMetadataService _metadataService;
        private readonly ISystemConfigService _configService;
        private readonly ILogger<MangaController> _logger;
        private const int MaxSearchTermLength = 500;

        public MangaController(
            IMangaRepository mangaRepository,
            IMangaPageService mangaPageService,
            IPublishEndpoint publishEndpoint,
            IPendingJobService pendingJobService,
            IMangaApiMetadataService metadataService,
            ISystemConfigService configService,
            ILogger<MangaController> logger)
        {
            _mangaRepository = mangaRepository;
            _mangaPageService = mangaPageService;
            _publishEndpoint = publishEndpoint;
            _pendingJobService = pendingJobService;
            _metadataService = metadataService;
            _configService = configService;
            _logger = logger;
        }

        /// <summary>
        /// Gets all manga
        /// </summary>
        /// <returns>A list of all manga</returns>
        /// <response code="200">Returns the list of manga</response>
        /// <response code="400">If paging parameters are invalid</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 100)
        {
            if (pageNumber < 1)
            {
                return this.ApiBadRequest("Page number must be greater than 0");
            }

            if (pageSize < 1 || pageSize > 100)
            {
                return this.ApiBadRequest("Page size must be between 1 and 100");
            }

            var (mangas, _) = await _mangaRepository.GetPagedAsync(pageNumber, pageSize, false);
            return Ok(mangas);
        }

        /// <summary>
        /// Gets a specific manga by ID
        /// </summary>
        /// <param name="id">The ID of the manga to retrieve</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>The requested manga</returns>
        /// <response code="200">Returns the manga</response>
        /// <response code="404">If the manga was not found</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("{id}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(MangaDTO), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<MangaDTO>> GetById(int id, [FromQuery] bool includeDetails = false)
        {
            var manga = await _mangaRepository.GetByIdAsync(id, includeDetails);

            if (manga == null)
            {
                return this.ApiNotFound($"Manga with ID {id} not found");
            }

            if (includeDetails)
            {
                TriggerPageThumbnailPreGeneration(id);
            }

            return Ok(manga);
        }

        /// <summary>
        /// Gets all manga with a specific tag
        /// </summary>
        /// <param name="tagId">The ID of the tag</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>A list of manga with the specified tag</returns>
        /// <response code="200">Returns the list of manga</response>
        /// <response code="404">If no mangas were found with the specified tag</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("tag/{tagId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetByTag(int tagId, [FromQuery] bool includeDetails = false)
        {
            var mangas = await _mangaRepository.GetByTagAsync(tagId, includeDetails);
            if (mangas == null || mangas.Count == 0)
            {
                return this.ApiNotFound($"No mangas found with tag ID {tagId}");
            }
            return Ok(mangas);
        }

        /// <summary>
        /// Gets all manga by a specific author
        /// </summary>
        /// <param name="authorId">The ID of the author</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>A list of manga by the specified author</returns>
        /// <response code="200">Returns the list of manga</response>
        /// <response code="404">If no mangas were found with the specified author</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("author/{authorId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetByAuthor(int authorId, [FromQuery] bool includeDetails = false)
        {
            var mangas = await _mangaRepository.GetByAuthorAsync(authorId, includeDetails);
            if (mangas == null || mangas.Count == 0)
            {
                return this.ApiNotFound($"No mangas found with author ID {authorId}");
            }
            return Ok(mangas);
        }

        /// <summary>
        /// Gets all manga in a specific series
        /// </summary>
        /// <param name="seriesId">The ID of the series</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>A list of manga in the specified series</returns>
        /// <response code="200">Returns the list of manga</response>
        /// <response code="404">If no mangas were found with the specified series</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("series/{seriesId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetBySeries(int seriesId, [FromQuery] bool includeDetails = false)
        {
            var mangas = await _mangaRepository.GetBySeriesAsync(seriesId, includeDetails);
            if (mangas == null || mangas.Count == 0)
            {
                return this.ApiNotFound($"No mangas found with series ID {seriesId}");
            }
            return Ok(mangas);
        }

        /// <summary>
        /// Gets all manga in a specific category
        /// </summary>
        /// <param name="categoryId">The ID of the category</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>A list of manga in the specified category</returns>
        /// <response code="200">Returns the list of manga</response>
        /// <response code="404">If no mangas were found with the specified category</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("category/{categoryId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetByCategory(int categoryId, [FromQuery] bool includeDetails = false)
        {
            var mangas = await _mangaRepository.GetByCategoryIdAsync(categoryId, includeDetails);
            if (mangas == null || mangas.Count == 0)
            {
                return NotFound($"No mangas found with category ID {categoryId}");
            }
            return Ok(mangas);
        }

        /// <summary>
        /// Gets all available categories
        /// </summary>
        /// <returns>A hierarchical list of categories</returns>
        /// <response code="200">Returns the list of categories</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("categories")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<CategoryDTO>), 200)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<CategoryDTO>>> GetAllCategories()
        {
            var categories = await _mangaRepository.GetAllCategoriesAsync();
            return Ok(categories);
        }

        /// <summary>
        /// Searches categories by name for autocomplete with server-side filtering.
        /// Optimized for large category lists (1000+).
        /// </summary>
        /// <param name="query">Search query to filter categories by name</param>
        /// <param name="limit">Maximum number of results to return (default: 100)</param>
        /// <param name="sortBy">Sort order: name_asc, name_desc, modified_desc, created_desc (default: name_asc)</param>
        /// <returns>A flat list of matching categories</returns>
        [HttpGet("categories/search")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<CategoryDTO>), 200)]
        public async Task<ActionResult<IEnumerable<CategoryDTO>>> SearchCategories(
            [FromQuery] string query = "",
            [FromQuery] int limit = 100,
            [FromQuery] string sortBy = "name_asc")
        {
            var categories = await _mangaRepository.SearchCategoriesAsync(query, limit, sortBy);
            return Ok(categories);
        }

        /// <summary>
        /// Gets a paginated list of categories with server-side filtering and sorting.
        /// Designed for browsing thousands of categories with full pagination support.
        /// </summary>
        /// <param name="query">Optional search query to filter categories by name</param>
        /// <param name="page">Page number (1-based, default: 1)</param>
        /// <param name="pageSize">Number of items per page (default: 50, max: 200)</param>
        /// <param name="sortBy">Sort order: name_asc, name_desc, modified_desc, created_desc (default: name_asc)</param>
        /// <returns>A paginated result containing categories and total count</returns>
        /// <response code="200">Returns the paginated list of categories</response>
        /// <response code="400">If the page parameters are invalid</response>
        [HttpGet("categories/paged")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(PagedResult<CategoryDTO>), 200)]
        [ProducesResponseType(400)]
        public async Task<ActionResult<PagedResult<CategoryDTO>>> GetCategoriesPaged(
            [FromQuery] string? query = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50,
            [FromQuery] string sortBy = "name_asc")
        {
            if (page < 1)
            {
                return this.ApiBadRequest("Page number must be greater than 0");
            }

            if (pageSize < 1 || pageSize > 200)
            {
                return this.ApiBadRequest("Page size must be between 1 and 200");
            }

            var (categories, totalCount) = await _mangaRepository.GetCategoriesPagedAsync(query, page, pageSize, sortBy);

            var result = new PagedResult<CategoryDTO>
            {
                Items = categories,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
            };

            return Ok(result);
        }

        /// <summary>
        /// Gets search suggestions for autocomplete based on a query string.
        /// Searches across tags, artists, authors, series, groups, characters, and parodies.
        /// </summary>
        /// <param name="query">The search query to match against entity names</param>
        /// <param name="limitPerType">Maximum number of suggestions per entity type (default: 5)</param>
        /// <returns>A list of search suggestions grouped by type</returns>
        /// <response code="200">Returns the list of search suggestions</response>
        [HttpGet("search/suggestions")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<SearchSuggestionDTO>), 200)]
        public async Task<ActionResult<IEnumerable<SearchSuggestionDTO>>> GetSearchSuggestions(
            [FromQuery] string query = "",
            [FromQuery] int limitPerType = 5)
        {
            var suggestions = await _mangaRepository.GetSearchSuggestionsAsync(query, limitPerType);
            return Ok(suggestions);
        }

        /// <summary>
        /// Ensures a category path exists and returns the leaf category
        /// </summary>
        /// <param name="pathSegments">The list of category names representing the path</param>
        /// <returns>The leaf category</returns>
        [HttpPost("categories/ensure")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(typeof(CategoryDTO), 200)]
        public async Task<ActionResult<CategoryDTO>> EnsureCategory([FromBody] List<string> pathSegments)
        {
            if (pathSegments == null || pathSegments.Count == 0)
                return BadRequest("Path segments cannot be empty");

            var category = await _mangaRepository.GetOrCreateCategoryPathAsync(pathSegments);

            var dto = new CategoryDTO
            {
                CategoryId = category.CategoryId,
                CategoryName = category.CategoryName ?? string.Empty,
                ParentCategoryId = category.ParentCategoryId,
                CreatedAt = category.CreatedAt,
                LastModified = category.LastModified,
                SubCategories = new List<CategoryDTO>()
            };
            return Ok(dto);
        }

        /// <summary>
        /// Gets a paged list of manga
        /// </summary>
        /// <param name="pageNumber">The page number (1-based)</param>
        /// <param name="pageSize">The number of items per page (max 100)</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>A paged list of manga</returns>
        /// <response code="200">Returns the paged list of manga</response>
        /// <response code="400">If the page parameters are invalid</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("paged")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(PagedResult<MangaDTO>), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<PagedResult<MangaDTO>>> GetPaged([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, [FromQuery] bool includeDetails = false)
        {
            if (pageNumber < 1)
            {
                return this.ApiBadRequest("Page number must be greater than 0");
            }

            if (pageSize < 1 || pageSize > 100)
            {
                return this.ApiBadRequest("Page size must be between 1 and 100");
            }

            var (items, totalCount) = await _mangaRepository.GetPagedAsync(pageNumber, pageSize, includeDetails);

            var result = new PagedResult<MangaDTO>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
            };

            return Ok(result);
        }

        /// <summary>
        /// Searches for manga by title or description
        /// </summary>
        /// <param name="term">The search term</param>
        /// <param name="pageNumber">The page number (1-based)</param>
        /// <param name="pageSize">The number of items per page (max 100)</param>
        /// <param name="includeDetails">Whether to include additional details</param>
        /// <returns>A list of manga matching the search term</returns>
        /// <response code="200">Returns the list of matching manga</response>
        /// <response code="400">If the search term is empty or page parameters are invalid</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("search")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> Search([FromQuery] string term, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, [FromQuery] bool includeDetails = false)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                return BadRequest("Search term cannot be empty");
            }

            if (term.Length > MaxSearchTermLength)
            {
                return this.ApiBadRequest($"Search term cannot exceed {MaxSearchTermLength} characters");
            }

            if (pageNumber < 1)
            {
                return this.ApiBadRequest("Page number must be greater than 0");
            }

            if (pageSize < 1 || pageSize > 100)
            {
                return this.ApiBadRequest("Page size must be between 1 and 100");
            }

            var results = await _mangaRepository.SearchAsync(term, pageNumber, pageSize, includeDetails);
            return Ok(results);
        }

        /// <summary>
        /// Advanced search with multiple filters (categories, tags, authors, artists, series, language, sorting)
        /// </summary>
        /// <param name="request">The advanced search request with filters</param>
        /// <returns>A paged list of manga matching the filters</returns>
        /// <response code="200">Returns the filtered and paged list of manga</response>
        /// <response code="400">If the request is invalid</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpPost("search/advanced")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(PagedResult<MangaDTO>), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<PagedResult<MangaDTO>>> AdvancedSearchAsync([FromBody] AdvancedSearchRequest request)
        {
            if (request == null)
            {
                request = new AdvancedSearchRequest();
            }

            // Cap array sizes to prevent abuse
            if (request.TagIds?.Count > 100) return this.ApiBadRequest("Too many tag IDs (max 100)");
            if (request.CategoryIds?.Count > 100) return this.ApiBadRequest("Too many category IDs (max 100)");
            if (request.AuthorIds?.Count > 100) return this.ApiBadRequest("Too many author IDs (max 100)");

            if (!string.IsNullOrWhiteSpace(request.Term) && request.Term.Length > MaxSearchTermLength)
            {
                return this.ApiBadRequest($"Search term cannot exceed {MaxSearchTermLength} characters");
            }

            if (request.PageNumber < 1)
            {
                request.PageNumber = 1;
            }

            if (request.PageSize < 1 || request.PageSize > 100)
            {
                request.PageSize = Math.Clamp(request.PageSize, 1, 100);
            }

            var (items, totalCount) = await _mangaRepository.AdvancedSearchAsync(request);

            var result = new PagedResult<MangaDTO>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = request.PageNumber,
                PageSize = request.PageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)request.PageSize)
            };

            return Ok(result);
        }

        /// <summary>
        /// Gets manga by file hash
        /// </summary>
        /// <param name="fileHash">The file hash to search for</param>
        /// <returns>A list of manga with the specified file hash</returns>
        /// <response code="200">Returns the list of matching manga</response>
        /// <response code="400">If the file hash is empty</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("hash/{fileHash}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaDTO>), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetByFileHashAsync(string fileHash)
        {
            if (string.IsNullOrWhiteSpace(fileHash))
            {
                return BadRequest("File hash cannot be empty");
            }

            var results = await _mangaRepository.SearchByFileHashAsync(fileHash);
            return Ok(results);
        }

        /// <summary>
        /// Creates a new manga
        /// </summary>
        /// <param name="mangaDto">The manga data to create</param>
        /// <returns>The created manga</returns>
        /// <response code="201">Returns the created manga</response>
        /// <response code="400">If the input is invalid</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(typeof(MangaDTO), 201)]
        [ProducesResponseType(400)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<MangaDTO>> CreateMangaAsync([FromBody] MangaDTO mangaDto)
        {
            if (mangaDto == null)
            {
                return BadRequest("Manga data is null");
            }

            var manga = MangaMapper.ToEntity(mangaDto);

            // Ensure ID is 0 so it gets generated
            manga.MangaId = 0;

            // Set default dates if needed
            if (manga.DateAdded == null) manga.DateAdded = DateTimeOffset.UtcNow;
            if (manga.DateUpdated == null) manga.DateUpdated = DateTimeOffset.UtcNow;

            var createdManga = await _mangaRepository.CreateAsync(manga);
            var createdDto = MangaMapper.ToDto(createdManga);

            return CreatedAtAction(nameof(GetById), new { id = createdDto.MangaId }, createdDto);
        }

        /// <summary>
        /// Updates an existing manga
        /// </summary>
        /// <param name="id">The ID of the manga to update</param>
        /// <param name="mangaDto">The updated manga data</param>
        /// <returns>No content</returns>
        /// <response code="204">If the update was successful</response>
        /// <response code="400">If the ID mismatch or input is invalid</response>
        /// <response code="404">If the manga was not found</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(204)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> UpdateMangaAsync(int id, [FromBody] MangaDTO mangaDto)
        {
            if (mangaDto == null)
            {
                return BadRequest("Manga data is null");
            }

            if (id != mangaDto.MangaId)
            {
                return BadRequest("Manga ID mismatch");
            }

            var exists = await _mangaRepository.ExistsAsync(id);
            if (!exists)
            {
                return this.ApiNotFound($"Manga with ID {id} not found");
            }

            var manga = MangaMapper.ToEntity(mangaDto);
            manga.DateUpdated = DateTimeOffset.UtcNow; // Force update timestamp

            await _mangaRepository.UpdateAsync(manga);

            // Update category LastModified when manga is updated
            if (manga.CategoryId.HasValue)
            {
                await _mangaRepository.UpdateCategoryLastModifiedAsync(manga.CategoryId.Value);
            }

            return NoContent();
        }

        /// <summary>
        /// Deletes a manga
        /// </summary>
        /// <param name="id">The ID of the manga to delete</param>
        /// <returns>No content</returns>
        /// <response code="204">If the delete was successful</response>
        /// <response code="404">If the manga was not found</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(204)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> DeleteMangaAsync(int id)
        {
            var exists = await _mangaRepository.ExistsAsync(id);
            if (!exists)
            {
                return this.ApiNotFound($"Manga with ID {id} not found");
            }

            await _mangaRepository.DeleteAsync(id);
            return NoContent();
        }

        /// <summary>
        /// Gets the thumbnail image for a specific manga
        /// </summary>
        /// <param name="mangaId">The ID of the manga</param>
        /// <returns>The thumbnail image</returns>
        /// <response code="200">Returns the thumbnail image</response>
        /// <response code="304">Thumbnail not modified (cached)</response>
        /// <response code="404">If the manga or thumbnail was not found</response>
        /// <response code="500">If there was an internal server error</response>
        [HttpGet("thumbnail/{mangaId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(FileContentResult), 200)]
        [ProducesResponseType(304)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<IActionResult> GetThumbnailAsync(int mangaId)
        {
            _logger.LogDebug("Received thumbnail request for manga {MangaId} with headers: If-Modified-Since = {IfModifiedSince}, If-None-Match = {IfNoneMatch}",
                mangaId,
                Request.Headers["If-Modified-Since"],
                Request.Headers["If-None-Match"]);

            var manga = await _mangaRepository.GetByIdAsync(mangaId, false);

            if (manga == null)
            {
                return NotFound($"Manga with ID {mangaId} not found");
            }

            if (string.IsNullOrEmpty(manga.ThumbnailPath))
            {
                _logger.LogWarning("GetThumbnailAsync: ThumbnailPath is null or empty for MangaID {MangaId}", mangaId);
                return NotFound($"Thumbnail not found for manga {mangaId}");
            }

            if (!System.IO.File.Exists(manga.ThumbnailPath))
            {
                _logger.LogWarning("GetThumbnailAsync: File not found on disk at '{ThumbnailPath}' for MangaID {MangaId}", manga.ThumbnailPath, mangaId);
                return NotFound($"Thumbnail not found for manga {mangaId}");
            }

            _logger.LogInformation("GetThumbnailAsync: Serving thumbnail from '{ThumbnailPath}' for MangaID {MangaId}", manga.ThumbnailPath, mangaId);

            var lastModified = System.IO.File.GetLastWriteTimeUtc(manga.ThumbnailPath);
            var eTag = GenerateETag(manga.ThumbnailPath);

            Response.Headers["Last-Modified"] = lastModified.ToString("R");
            Response.Headers["ETag"] = eTag;

            // Conditional Request Handling (per RFC 7232, either match triggers 304)
            var notModified = false;
            if (Request.Headers.TryGetValue("If-None-Match", out var ifNoneMatch) && ifNoneMatch == eTag)
            {
                notModified = true;
            }
            else if (Request.Headers.TryGetValue("If-Modified-Since", out var ifModifiedSince) &&
                DateTime.TryParse(ifModifiedSince, out var modifiedSince) &&
                lastModified <= modifiedSince)
            {
                notModified = true;
            }

            if (notModified)
            {
                _logger.LogDebug("Returning 304 Not Modified for manga {MangaId}", mangaId);
                return StatusCode(304);
            }

            // Stream file for efficiency
            var stream = new FileStream(manga.ThumbnailPath, FileMode.Open, FileAccess.Read, FileShare.Read);

            // Cache for 1 hour publicly
            Response.Headers["Cache-Control"] = "public, max-age=3600";

            return File(stream, "image/webp", enableRangeProcessing: true);
        }

        /// <summary>
        /// Downloads the manga archive file
        /// </summary>
        /// <param name="id">The ID of the manga</param>
        /// <returns>The manga archive file for download</returns>
        [HttpGet("{id}/download")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Download(int id)
        {
            var manga = await _mangaRepository.GetByIdAsync(id, false);
            if (manga == null)
            {
                return NotFound($"Manga with ID {id} not found");
            }

            if (string.IsNullOrEmpty(manga.FilePath) || !System.IO.File.Exists(manga.FilePath))
            {
                _logger.LogWarning("Download: File not found on disk at '{FilePath}' for MangaID {MangaId}", manga?.FilePath, id);
                return this.ApiNotFound("Manga file not found on disk");
            }

            var fileName = System.IO.Path.GetFileName(manga.FilePath);
            var fileInfo = new FileInfo(manga.FilePath);

            // Reject downloads over 4GB to prevent excessive resource consumption
            const long maxDownloadSize = 4L * 1024 * 1024 * 1024; // 4GB
            if (fileInfo.Length > maxDownloadSize)
            {
                return this.ApiBadRequest($"File too large for download ({fileInfo.Length / (1024 * 1024)}MB). Maximum allowed is 4GB.");
            }

            var stream = new FileStream(manga.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);

            // Try to determine content type
            string contentType = "application/octet-stream";
            var extension = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
            if (extension == ".zip" || extension == ".cbz") contentType = "application/zip";
            else if (extension == ".rar" || extension == ".cbr") contentType = "application/x-rar-compressed";
            else if (extension == ".7z") contentType = "application/x-7z-compressed";

            return File(stream, contentType, fileName, enableRangeProcessing: true);
        }

        /// <summary>
        /// Gets the list of pages in a manga
        /// </summary>
        [HttpGet("{id}/pages")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(PageListResponse), 200)]
        public async Task<ActionResult<PageListResponse>> GetPages(int id)
        {
            var result = await _mangaPageService.GetPageListAsync(id, HttpContext.RequestAborted);
            if (result == null) return NotFound();

            TriggerPageThumbnailPreGeneration(id);

            return Ok(result);
        }

        /// <summary>
        /// Gets a specific page image from a manga
        /// </summary>
        [HttpGet("{id}/page/{pageNumber}")]
        [AllowAnonymous]
        [ResponseCache(Duration = 86400, VaryByHeader = "Accept")]
        public async Task<IActionResult> GetPage(int id, int pageNumber)
        {
            var stream = await _mangaPageService.GetPageStreamAsync(id, pageNumber, HttpContext.RequestAborted);
            if (stream == null) return NotFound();

            var contentType = DetectImageContentType(stream);
            return File(stream, contentType);
        }

        /// <summary>
        /// Gets a thumbnail for a specific page
        /// </summary>
        [HttpGet("{id}/page/{pageNumber}/thumbnail")]
        [AllowAnonymous]
        [ResponseCache(Duration = 86400)]
        public async Task<IActionResult> GetPageThumbnail(int id, int pageNumber)
        {
            var stream = await _mangaPageService.GetPageThumbnailStreamAsync(id, pageNumber, HttpContext.RequestAborted);
            if (stream == null) return NotFound();
            return File(stream, "image/webp");
        }

        private static string DetectImageContentType(Stream stream)
        {
            if (stream.Length >= 4 && stream.CanSeek)
            {
                Span<byte> header = stackalloc byte[4];
                var bytesRead = stream.Read(header);
                stream.Seek(0, SeekOrigin.Begin);

                if (bytesRead >= 4)
                {
                    // PNG: 89 50 4E 47
                    if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
                        return "image/png";
                    // GIF: 47 49 46
                    if (header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46)
                        return "image/gif";
                    // WebP/RIFF: 52 49 46 46
                    if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46)
                        return "image/webp";
                }
            }

            return "image/jpeg";
        }

        private void TriggerPageThumbnailPreGeneration(int mangaId)
        {
            var preGeneratePageCount = _configService.GetValue("MangaPageService.PreGeneratePageThumbnailCount", 3);
            if (preGeneratePageCount <= 0)
            {
                return;
            }

            _mangaPageService
                .PreGeneratePageThumbnailsAsync(mangaId, preGeneratePageCount, HttpContext.RequestAborted)
                .FireAndForget(_logger, $"Pre-generating page thumbnails for manga {mangaId}");
        }

        private static string GenerateETag(string filePath)
        {
            var fileInfo = new System.IO.FileInfo(filePath);
            // Use file size and last write time for ETag instead of reading entire file
            var etagInput = $"{fileInfo.Length}-{fileInfo.LastWriteTimeUtc.Ticks}";
            // MD5 is used here for generating ETag values for HTTP caching, not cryptographic security
#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
            var hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(etagInput));
#pragma warning restore CA5351
            return $"\"{Convert.ToBase64String(hash)}\"";
        }

        /// <summary>
        /// Increments the view count for a specific manga
        /// </summary>
        /// <param name="id">The ID of the manga</param>
        /// <returns>No content</returns>
        [HttpPost("{id}/view")]
        [AllowAnonymous]
        [ProducesResponseType(204)]
        public async Task<IActionResult> IncrementViewCount(int id)
        {
            await _mangaRepository.IncrementViewCountAsync(id);
            return NoContent();
        }

        /// <summary>
        /// Increments the search count for a specific manga
        /// </summary>
        /// <param name="id">The ID of the manga</param>
        /// <returns>No content</returns>
        [HttpPost("{id}/search-metric")]
        [AllowAnonymous]
        [ProducesResponseType(204)]
        public async Task<IActionResult> IncrementSearchCount(int id)
        {
            await _mangaRepository.IncrementSearchCountAsync(id);
            return NoContent();
        }

        /// <summary>
        /// Rates a manga
        /// </summary>
        /// <param name="id">The ID of the manga</param>
        /// <param name="request">The rating request</param>
        /// <returns>The new average rating</returns>
        [HttpPost("{id}/rate")]
        [Authorize]
        [ProducesResponseType(typeof(double), 200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> RateManga(int id, [FromBody] RateMangaRequest request)
        {
            if (request == null) return BadRequest("Invalid request");

            // Get user ID from authenticated claims instead of request body
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId)) return Unauthorized("User not authenticated");

            var newAverage = await _mangaRepository.AddOrUpdateRatingAsync(id, userId, request.Rating);
            return Ok(newAverage);
        }

        /// <summary>
        /// Gets the current user's rating for a manga
        /// </summary>
        /// <param name="id">The ID of the manga</param>
        /// <returns>The user's rating or null</returns>
        [HttpGet("{id}/user-rating")]
        [Authorize]
        [ProducesResponseType(typeof(int?), 200)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> GetUserRating(int id)
        {
            // Get user ID from authenticated claims
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId)) return Unauthorized("User not authenticated");

            var rating = await _mangaRepository.GetUserRatingAsync(id, userId);
            return Ok(rating);
        }

        /// <summary>
        /// Manually triggers thumbnail regeneration for a manga
        /// </summary>
        /// <param name="id">Manga ID</param>
        /// <returns>Accepted if queued</returns>
        [HttpPost("{id}/thumbnail/regen")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RegenerateThumbnail(int id)
        {
            var manga = await _mangaRepository.GetByIdAsync(id);
            if (manga == null) return NotFound();

            const string JobType = "ProcessMangaThumbnail";

            // Check if already pending
            if (!await _pendingJobService.TryAddPendingJobAsync(JobType, manga.MangaId.ToString(CultureInfo.InvariantCulture)))
            {
                return Conflict(new { Message = "Thumbnail generation is already pending for this manga." });
            }

            await _publishEndpoint.Publish<IProcessMangaThumbnailJob>(new
            {
                MangaId = manga.MangaId,
                FilePath = manga.FilePath,
                ForceUpdate = true
            });

            _logger.LogInformation("Manually queued thumbnail regeneration for manga {MangaId}", id);
            return Accepted(new { Message = "Thumbnail regeneration queued." });
        }

        /// <summary>
        /// Searches for external metadata for a specific manga
        /// </summary>
        /// <param name="id">The Manga ID</param>
        /// <param name="query">Optional search query. If empty, uses manga title.</param>
        /// <returns>List of metadata candidates</returns>
        [HttpPost("{id}/metadata/search")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(typeof(IEnumerable<MangaMetadataResult>), 200)]
        [ProducesResponseType(404)]
        public async Task<ActionResult<IEnumerable<MangaMetadataResult>>> SearchMetadata(int id, [FromQuery] string? query = null)
        {
            var manga = await _mangaRepository.GetByIdAsync(id);
            if (manga == null) return NotFound($"Manga {id} not found");

            var searchQuery = !string.IsNullOrWhiteSpace(query) ? query : manga.Title;
            if (string.IsNullOrWhiteSpace(searchQuery)) return BadRequest("No search query available");

            try
            {
                var results = await _metadataService.SearchMangaAsync(searchQuery);
                return Ok(results);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                _logger.LogWarning(ex, "External metadata search rate limited for manga {MangaId} query '{Query}'", id, searchQuery);
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    Message = "External metadata provider rate limited. Please wait and try again."
                });
            }
            catch (HttpRequestException ex) when ((int?)ex.StatusCode >= 500)
            {
                _logger.LogWarning(ex, "External metadata provider server error for manga {MangaId} query '{Query}'", id, searchQuery);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    Message = "External metadata provider is currently unavailable. Please try again later."
                });
            }
        }

        /// <summary>
        /// Applies a specific metadata result to a manga
        /// </summary>
        /// <param name="id">The Manga ID</param>
        /// <param name="result">The metadata result to apply</param>
        /// <returns>Result of application</returns>
        [HttpPost("{id}/metadata/apply")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> ApplyMetadata(int id, [FromBody] MangaMetadataResult result)
        {
            if (result == null) return BadRequest("Metadata result is required");

            var mangaDto = await _mangaRepository.GetByIdAsync(id);
            if (mangaDto == null) return NotFound($"Manga {id} not found");

            var manga = MangaMapper.ToEntity(mangaDto);
            var success = await _metadataService.ApplyMetadataResultAsync(manga, result);

            if (success)
            {
                // Update category LastModified when metadata is applied
                if (manga.CategoryId.HasValue)
                {
                    await _mangaRepository.UpdateCategoryLastModifiedAsync(manga.CategoryId.Value);
                }
                return Ok(new { Message = "Metadata applied successfully" });
            }
            return BadRequest(new { Message = "Failed to apply metadata" });
        }
    }

    /// <summary>
    /// Represents a paged result of items
    /// </summary>
    /// <typeparam name="T">The type of items in the result</typeparam>
    public class PagedResult<T>
    {
        /// <summary>
        /// The items in the current page
        /// </summary>
        public List<T> Items { get; set; } = new List<T>();

        /// <summary>
        /// The total number of items across all pages
        /// </summary>
        public int TotalCount { get; set; }

        /// <summary>
        /// The current page number (1-based)
        /// </summary>
        public int PageNumber { get; set; }

        /// <summary>
        /// The number of items per page
        /// </summary>
        public int PageSize { get; set; }

        /// <summary>
        /// The total number of pages
        /// </summary>
        public int TotalPages { get; set; }
    }
}
