using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IMangaFileService
    {
        /// <summary>
        /// Scans a directory for manga files and adds them to the database
        /// </summary>
        /// <param name="directoryPath">The directory to scan</param>
        /// <param name="includeSubdirectories">Whether to include subdirectories in the scan</param>
        /// <param name="fileExtensions">The file extensions to look for (e.g., .zip, .cbz)</param>
        /// <returns>The number of manga files processed</returns>
        Task<int> ScanDirectoryAsync(string directoryPath, bool includeSubdirectories = true, string[]? fileExtensions = null);

        /// <summary>
        /// Processes a single manga file and adds it to the database
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <returns>The processed manga entity or null if processing failed</returns>
        Task<Manga?> ProcessMangaFileAsync(string filePath);

        /// <summary>
        /// Extracts metadata from a manga file name using regex patterns
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <returns>A dictionary of extracted metadata</returns>
        Task<Dictionary<string, string>> ExtractMetadataFromFilenameAsync(string filePath);

        /// <summary>
        /// Gets the list of directories being monitored
        /// </summary>
        /// <returns>List of monitored directory paths</returns>
        Task<List<string>> GetMonitoredDirectoriesAsync();

        /// <summary>
        /// Adds a directory to the monitoring list
        /// </summary>
        /// <param name="directoryPath">The directory path to monitor</param>
        /// <returns>True if the directory was added successfully</returns>
        Task<bool> AddMonitoredDirectoryAsync(string directoryPath);

        /// <summary>
        /// Removes a directory from the monitoring list
        /// </summary>
        /// <param name="directoryPath">The directory path to stop monitoring</param>
        /// <returns>True if the directory was removed successfully</returns>
        Task<bool> RemoveMonitoredDirectoryAsync(string directoryPath);
    }
}