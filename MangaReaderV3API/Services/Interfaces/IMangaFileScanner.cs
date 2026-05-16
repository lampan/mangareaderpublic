using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IMangaFileScanner
    {
        /// <summary>
        /// Scans a directory and all its subdirectories for manga files and adds them to the database
        /// </summary>
        /// <param name="directoryPath">The root directory to scan</param>
        /// <param name="cancellationToken">Optional cancellation token to cancel the operation</param>
        /// <returns>A tuple containing the number of files processed and the number of files added</returns>
        Task<(int processed, int added)> ScanDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default);


        /// <summary>
        /// Processes a single manga file and adds it to the database if it doesn't already exist
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <param name="cancellationToken">Optional cancellation token to cancel the operation</param>
        /// <returns>The created manga entity or null if the file was skipped</returns>
        Task<Manga?> ProcessMangaFileAsync(string filePath, CancellationToken cancellationToken = default);

        /// <summary>
        /// Processes a single manga file and adds it to the database if it doesn't already exist
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <param name="forceUpdate">Whether to update the manga if it already exists</param>
        /// <param name="cancellationToken">Optional cancellation token to cancel the operation</param>
        /// <param name="deferSave">If true, does not commit new manga to DB (for bulk imports)</param>
        /// <param name="scanRootPath">Optional: The root path from which the scan was initiated. Used for relative path calculations.</param>
        /// <returns>The created manga entity or null if the file was skipped</returns>
        Task<Manga?> ProcessMangaFileAsync(string filePath, bool forceUpdate, bool deferSave = false, string? scanRootPath = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Extracts metadata for a specific manga (deferred job)
        /// </summary>
        Task ExtractMetadataForMangaAsync(int mangaId, string? filePath = null, bool forceUpdate = false, string? metadataPath = null);
    }
}