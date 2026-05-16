using System.Collections.Generic;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Services.Interfaces
{
    /// <summary>
    /// Interface for fetching external API metadata for manga
    /// </summary>
    public interface IMangaApiMetadataService
    {
        /// <summary>
        /// Fetches metadata from external APIs for a manga
        /// </summary>
        /// <param name="manga">The manga to fetch metadata for</param>
        /// <returns>Dictionary of metadata fetched from APIs</returns>
        Task<Dictionary<string, object>> FetchApiMetadataAsync(Manga manga);

        /// <summary>
        /// Applies API metadata to a manga entity
        /// </summary>
        /// <param name="manga">The manga to update</param>
        /// <param name="metadata">The metadata from API</param>
        /// <param name="apiSource">The source API name</param>
        /// <returns>True if metadata was successfully applied</returns>
        Task<bool> ApplyApiMetadataAsync(Manga manga, Dictionary<string, object> metadata, string apiSource);

        /// <summary>
        /// Gets unprocessed manga that need API metadata fetching
        /// </summary>
        /// <param name="limit">Maximum number of manga to return</param>
        /// <returns>List of manga that haven't been API processed</returns>
        Task<List<Manga>> GetUnprocessedMangaAsync(int limit = 10);

        /// <summary>
        /// Marks a manga as API processed
        /// </summary>
        /// <param name="mangaId">The manga ID</param>
        /// <param name="apiSource">The API source used</param>
        /// <param name="success">Whether the processing was successful</param>
        /// <param name="errorMessage">Error message if processing failed</param>
        Task MarkAsApiProcessedAsync(int mangaId, string apiSource, bool success, string? errorMessage = null);

        /// <summary>
        /// Searches for manga metadata using external APIs
        /// </summary>
        /// <param name="query">The search query (usually title)</param>
        /// <returns>List of potential matches</returns>
        Task<List<MangaReaderAPI.Data.Models.DTO.MangaMetadataResult>> SearchMangaAsync(string query);

        /// <summary>
        /// Applies a specific metadata result to a manga
        /// </summary>
        /// <param name="manga">The manga to update</param>
        /// <param name="result">The selected metadata result</param>
        /// <returns>True if applied successfully</returns>
        Task<bool> ApplyMetadataResultAsync(Manga manga, MangaReaderAPI.Data.Models.DTO.MangaMetadataResult result);
    }
}