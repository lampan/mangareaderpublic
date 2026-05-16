using System.Text;
using System.Text.Json;
using Microsoft.JSInterop;

namespace MangaReaderV3Web.Services
{
    /// <summary>
    /// Service to interact with the TypeScript-generated API client
    /// </summary>
    public class TypeScriptClientService
    {
        private readonly IJSRuntime _jsRuntime;
        private readonly ILogger<TypeScriptClientService> _logger;

        public TypeScriptClientService(IJSRuntime jsRuntime, ILogger<TypeScriptClientService> logger)
        {
            _jsRuntime = jsRuntime;
            _logger = logger;
        }

        /// <summary>
        /// Initialize the TypeScript client
        /// </summary>
        public async Task InitializeAsync()
        {
            try
            {
                await _jsRuntime.InvokeVoidAsync("initializeApiClient");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error initializing TypeScript client");
                throw;
            }
        }

        /// <summary>
        /// Set auth token for the TypeScript client
        /// </summary>
        public async Task SetAuthTokenAsync(string token)
        {
            try
            {
                await _jsRuntime.InvokeVoidAsync("setApiClientAuthToken", token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error setting auth token for TypeScript client");
                throw;
            }
        }

        /// <summary>
        /// Generic method to call any API endpoint from the TypeScript client
        /// </summary>
        public async Task<TResult> InvokeApiMethodAsync<TResult>(string methodName, params object[] args)
        {
            try
            {
                return await _jsRuntime.InvokeAsync<TResult>("invokeApiMethod", methodName, args);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error invoking API method {MethodName}", methodName);
                throw;
            }
        }

        /// <summary>
        /// Get all manga
        /// </summary>
        public async Task<IEnumerable<TSMangaDto>> GetAllMangaAsync()
        {
            return await InvokeApiMethodAsync<IEnumerable<TSMangaDto>>("getAll");
        }

        /// <summary>
        /// Get manga by ID
        /// </summary>
        public async Task<TSMangaDto> GetMangaByIdAsync(int id, bool includeDetails = false)
        {
            return await InvokeApiMethodAsync<TSMangaDto>("getById", id, includeDetails);
        }

        /// <summary>
        /// Get paged manga results
        /// </summary>
        public async Task<PagedResult<TSMangaDto>> GetPagedMangaAsync(int pageNumber = 1, int pageSize = 20, bool includeDetails = false)
        {
            return await InvokeApiMethodAsync<PagedResult<TSMangaDto>>("getPaged", pageNumber, pageSize, includeDetails);
        }

        /// <summary>
        /// Search manga by term
        /// </summary>
        public async Task<PagedResult<TSMangaDto>> SearchMangaAsync(string term, int pageNumber = 1, int pageSize = 20, bool includeDetails = false)
        {
            return await InvokeApiMethodAsync<PagedResult<TSMangaDto>>("search", term, pageNumber, pageSize, includeDetails);
        }

        /// <summary>
        /// Get manga by tag
        /// </summary>
        public async Task<IEnumerable<TSMangaDto>> GetMangaByTagAsync(int tagId, bool includeDetails = false)
        {
            return await InvokeApiMethodAsync<IEnumerable<TSMangaDto>>("getByTag", tagId, includeDetails);
        }

        /// <summary>
        /// Get manga by author
        /// </summary>
        public async Task<IEnumerable<TSMangaDto>> GetMangaByAuthorAsync(int authorId, bool includeDetails = false)
        {
            return await InvokeApiMethodAsync<IEnumerable<TSMangaDto>>("getByAuthor", authorId, includeDetails);
        }

        /// <summary>
        /// Get manga by series
        /// </summary>
        public async Task<IEnumerable<TSMangaDto>> GetMangaBySeriesAsync(int seriesId, bool includeDetails = false)
        {
            return await InvokeApiMethodAsync<IEnumerable<TSMangaDto>>("getBySeries", seriesId, includeDetails);
        }
    }

    /// <summary>
    /// Model classes to match the TypeScript client
    /// </summary>
    public class TSMangaDto
    {
        public int MangaId { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Publisher { get; set; }
        public List<string> Parodies { get; set; }
        public DateTime? PublicationDate { get; set; }
        public string ThumbnailUrl { get; set; }
        public string FilePath { get; set; }
        public string FileHash { get; set; }
        public long FileSize { get; set; }
        public DateTime? DateAdded { get; set; }
        public DateTime? DateUpdated { get; set; }
        public DateTime? DateRead { get; set; }
        public DateTime? DateCompleted { get; set; }
        public int? Rating { get; set; }
        public string Status { get; set; }
        public string Source { get; set; }
        public string SourceId { get; set; }
        public string SourceUrl { get; set; }
        public string URL { get; set; }
        public int? TotalPages { get; set; }
        public string Language { get; set; }
        public List<string> Characters { get; set; }
        public List<string> Locations { get; set; }
        public int? ViewCount { get; set; }
        public int? SearchCount { get; set; }
    }

    public class PagedResult<T>
    {
        public List<T> Items { get; set; } = new List<T>();
        public int? TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
    }

    /// <summary>
    /// Model for manga page
    /// </summary>
    public class MangaPageDto
    {
        public int PageId { get; set; }
        public int MangaId { get; set; }
        public int PageNumber { get; set; }
        public string ImageUrl { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public long FileSize { get; set; }
    }
}