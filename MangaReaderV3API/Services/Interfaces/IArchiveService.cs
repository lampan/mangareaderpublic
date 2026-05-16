using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace MangaReaderAPI.Services.Interfaces
{
    /// <summary>
    /// Interface for handling archive files
    /// </summary>
    public interface IArchiveService
    {
        /// <summary>
        /// Gets the total number of pages in an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>The number of pages</returns>
        int GetTotalPages(string filePath);

        /// <summary>
        /// Gets a list of all entries in an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>A list of entry paths</returns>
        List<string> GetEntries(string filePath);

        /// <summary>
        /// Gets a list of all image entries in an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>A list of image entry paths</returns>
        List<string> GetImageEntries(string filePath);

        /// <summary>
        /// Extracts a specific entry from an archive file
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <param name="entryPath">The path of the entry to extract</param>
        /// <returns>A stream containing the extracted entry</returns>
        Task<Stream> ExtractEntryAsync(string filePath, string entryPath);

        /// <summary>
        /// Extracts a specific entry from an archive file to a destination path
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <param name="entryPath">The path of the entry to extract</param>
        /// <param name="destinationPath">The path to extract the entry to</param>
        /// <returns>True if the extraction was successful</returns>
        Task<bool> ExtractEntryToFileAsync(string filePath, string entryPath, string destinationPath);

        /// <summary>
        /// Finds a metadata file in an archive
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>The path of the metadata file, or null if not found</returns>
        string? FindMetadataFile(string filePath);

        /// <summary>
        /// Analyzes an archive to get page count and metadata file path in a single pass
        /// </summary>
        /// <param name="filePath">The path to the archive file</param>
        /// <returns>A tuple containing total pages and optional metadata entry path</returns>
        Task<(int TotalPages, string? MetadataEntryPath)> AnalyzeArchiveAsync(string filePath);
    }
}