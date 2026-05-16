using System.Text.RegularExpressions;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IFileProcessingHelper
    {
        /// <summary>
        /// Normalizes a file path to ensure consistent format across different operating systems
        /// </summary>
        /// <param name="path">The path to normalize</param>
        /// <returns>The normalized path</returns>
        string NormalizePath(string path);

        /// <summary>
        /// Sanitizes a filename by replacing invalid characters with a safe alternative
        /// </summary>
        /// <param name="filename">The filename to sanitize</param>
        /// <returns>A sanitized filename safe for use on the current filesystem</returns>
        string SanitizeFilename(string filename);
    }
}