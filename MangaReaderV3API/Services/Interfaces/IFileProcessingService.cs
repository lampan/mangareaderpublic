using MangaReaderAPI.Data.Models;
using Microsoft.AspNetCore.Http;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IFileProcessingService
    {
        /// <summary>
        /// Generates a hash for a file to identify duplicates
        /// </summary>
        /// <param name="filePath">The path to the file</param>
        /// <returns>The file hash as a string</returns>
        Task<string> GenerateFileHashAsync(string filePath);

        /// <summary>
        /// Calculates a hash for a file to identify duplicates (alias for GenerateFileHashAsync)
        /// </summary>
        /// <param name="filePath">The path to the file</param>
        /// <returns>The file hash as a string</returns>
        Task<string> CalculateFileHashAsync(string filePath);

        /// <summary>
        /// Creates a thumbnail for a manga
        /// </summary>
        /// <param name="mangaEntity">The manga entity</param>
        /// <returns>A MangaPage object containing the thumbnail information</returns>
        Task<MangaPage?> CreateMangaThumbnailAsync(Manga? mangaEntity);

        /// <summary>
        /// Creates a thumbnail for a manga file
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <returns>A MangaPage object containing the thumbnail information</returns>
        Task<MangaPage?> CreateThumbnailAsync(string? filePath);

        /// <summary>
        /// Creates thumbnails for all pages in a manga
        /// </summary>
        /// <param name="mangaEntity">The manga entity</param>
        /// <returns>A list of MangaPage objects containing thumbnail information for each page</returns>
        Task<List<MangaPage>> CreateAllMangaThumbnailsAsync(Manga? mangaEntity);

        /// <summary>
        /// Saves an uploaded file to disk
        /// </summary>
        /// <param name="file">The uploaded file</param>
        /// <returns>The path where the file was saved</returns>
        Task<string> SaveFileAsync(IFormFile file);

        /// <summary>
        /// Creates a thumbnail from an already-open archive context (more efficient)
        /// </summary>
        /// <param name="archiveContext">The open archive context</param>
        /// <returns>A MangaPage object containing the thumbnail information</returns>
        Task<MangaPage?> CreateThumbnailFromContextAsync(ArchiveContext archiveContext);
    }
}