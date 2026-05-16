using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace MangaReaderAPI.Services.Interfaces
{
    /// <summary>
    /// Interface for reading metadata from manga files
    /// </summary>
    public interface IMangaMetadataReader
    {
        /// <summary>
        /// Reads metadata from a stream
        /// </summary>
        /// <param name="stream">The stream containing metadata</param>
        /// <param name="fileExtension">The file extension (.yaml, .json, etc.)</param>
        /// <returns>A dictionary containing the metadata</returns>
        Task<Dictionary<string, object>> ReadMetadataAsync(Stream stream, string fileExtension);

        /// <summary>
        /// Processes metadata data into a format usable by the application
        /// </summary>
        /// <param name="data">The raw metadata</param>
        /// <returns>A tuple containing processed metadata and tags</returns>
        (Dictionary<string, object> Metadata, List<string> Tags) ProcessMetadataData(Dictionary<string, object> data);

        /// <summary>
        /// Extracts metadata from a manga file
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <returns>A dictionary containing the metadata</returns>
        Task<Dictionary<string, object>> ExtractMetadataAsync(string filePath);
    }
}