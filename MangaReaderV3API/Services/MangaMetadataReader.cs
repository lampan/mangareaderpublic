using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using SharpCompress.Archives;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace MangaReaderAPI.Services
{
    public enum MetadataKey
    {
        Artist,
        Circle,
        Parody,
        Authors,
        Characters,
        Group,
        Event,
        Series,
        Magazine,
        Title,
        SourceUrl,
        Url,
        Publisher,
        Description,
        Language,
        Source,
        ViewCount,
        SearchCount,
        LastViewed,
        LastSearched,
        Tags
    }

    public partial class MangaMetadataReader(ILogger<MangaMetadataReader> logger) : IMangaMetadataReader
    {

        public async Task<Dictionary<string, object>> ReadMetadataAsync(Stream stream, string? fileExtension)
        {
            ArgumentNullException.ThrowIfNull(stream);

            fileExtension = fileExtension?.ToLowerInvariant() ?? ".json";

            try
            {
                var reader = new StreamReader(stream);

                if (fileExtension.Equals(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var jsonData = await JsonSerializer.DeserializeAsync<Dictionary<string, object>>(reader.BaseStream);
                    return jsonData ?? [];
                }
                else if (fileExtension.Equals(".yaml", StringComparison.OrdinalIgnoreCase) ||
                         fileExtension.Equals(".yml", StringComparison.OrdinalIgnoreCase))
                {
                    var deserializer = new DeserializerBuilder()
                        .WithNamingConvention(CamelCaseNamingConvention.Instance)
                        .IgnoreUnmatchedProperties()
                        .Build();
                    var yamlData = deserializer.Deserialize<Dictionary<string, object>>(reader);
                    return yamlData ?? [];
                }
                else
                {
                    LogUnsupportedMetadataExtension(logger, fileExtension);
                    return [];
                }
            }
            catch (Exception ex)
            {
                LogMetadataReadError(logger, fileExtension ?? "unknown", ex);
                return [];
            }
        }

        private static MetadataKey? GetMetadataKeyFromString(string key)
        {
            if (Enum.TryParse<MetadataKey>(key, true, out var result))
            {
                return result;
            }
            return null;
        }

        private static string GetStringFromMetadataKey(MetadataKey key)
        {
            return key.ToString().ToLower(System.Globalization.CultureInfo.InvariantCulture);
        }

        public (Dictionary<string, object> Metadata, List<string> Tags) ProcessMetadataData(Dictionary<string, object> data)
        {
            var metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            List<string> tags = [];

            foreach (var entry in data)
            {
                var metadataKey = GetMetadataKeyFromString(entry.Key);

                if (metadataKey == null)
                {
                    // Store unknown keys as-is
                    metadata[entry.Key] = entry.Value;
                    continue;
                }

                switch (metadataKey)
                {
                    case MetadataKey.Artist:
                    case MetadataKey.Circle:
                    case MetadataKey.Parody:
                    case MetadataKey.Authors:
                    case MetadataKey.Characters:
                    case MetadataKey.Group:
                    case MetadataKey.Event:
                    case MetadataKey.Series:
                        if (entry.Value is JsonElement element)
                        {
                            ProcessJsonElement(metadata, GetStringFromMetadataKey((MetadataKey)metadataKey), element);
                        }
                        else if (entry.Value is List<object> list)
                        {
                            ProcessObjectList(metadata, GetStringFromMetadataKey((MetadataKey)metadataKey), list);
                        }
                        else if (entry.Value is string str)
                        {
                            metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = str;
                        }
                        break;

                    case MetadataKey.Magazine:
                    case MetadataKey.Title:
                    case MetadataKey.SourceUrl:
                    case MetadataKey.Url:
                    case MetadataKey.Publisher:
                    case MetadataKey.Description:
                    case MetadataKey.Language:
                    case MetadataKey.Source:
                        if (entry.Value is JsonElement stringElement && stringElement.ValueKind == JsonValueKind.String)
                        {
                            var value = stringElement.GetString();
                            if (value != null)
                            {
                                metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = value;
                            }
                        }
                        else if (entry.Value is string str)
                        {
                            metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = str;
                        }
                        break;

                    case MetadataKey.ViewCount:
                    case MetadataKey.SearchCount:
                        if (entry.Value is JsonElement countElement &&
                            (countElement.ValueKind == JsonValueKind.Number ||
                             countElement.ValueKind == JsonValueKind.String))
                        {
                            if (countElement.ValueKind == JsonValueKind.Number)
                            {
                                metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = countElement.GetInt32();
                            }
                            else
                            {
                                if (int.TryParse(countElement.GetString(), out var count))
                                {
                                    metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = count;
                                }
                            }
                        }
                        else if (entry.Value is int intValue)
                        {
                            metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = intValue;
                        }
                        break;

                    case MetadataKey.LastViewed:
                    case MetadataKey.LastSearched:
                        if (entry.Value is JsonElement dateElement &&
                            dateElement.ValueKind == JsonValueKind.String)
                        {
                            if (DateTime.TryParse(dateElement.GetString(), out var date))
                            {
                                metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = date;
                            }
                        }
                        else if (entry.Value is DateTime dateTime)
                        {
                            metadata[GetStringFromMetadataKey((MetadataKey)metadataKey)] = dateTime;
                        }
                        break;

                    case MetadataKey.Tags:
                        if (entry.Value is JsonElement tagElement)
                        {
                            if (tagElement.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var tag in tagElement.EnumerateArray())
                                {
                                    if (tag.ValueKind == JsonValueKind.String)
                                    {
                                        var tagValue = tag.GetString();
                                        if (tagValue != null)
                                        {
                                            tags.Add(tagValue);
                                        }
                                    }
                                }
                            }
                            else if (tagElement.ValueKind == JsonValueKind.String)
                            {
                                var tagString = tagElement.GetString();
                                if (!string.IsNullOrEmpty(tagString))
                                {
                                    tags.AddRange(tagString.Split(',', StringSplitOptions.RemoveEmptyEntries)
                                        .Select(t => t.Trim()));
                                }
                            }
                        }
                        else if (entry.Value is List<object> tagList)
                        {
                            foreach (var tag in tagList)
                            {
                                if (tag is JsonElement tagJsonElement && tagJsonElement.ValueKind == JsonValueKind.String)
                                {
                                    var tagValue = tagJsonElement.GetString();
                                    if (tagValue != null)
                                    {
                                        tags.Add(tagValue);
                                    }
                                }
                                else if (tag is string tagStr)
                                {
                                    tags.Add(tagStr);
                                }
                            }
                        }
                        else if (entry.Value is string tagString)
                        {
                            tags.AddRange(tagString.Split(',', StringSplitOptions.RemoveEmptyEntries)
                                .Select(t => t.Trim()));
                        }
                        break;
                }
            }

            return (metadata, tags);
        }

        private static void ProcessJsonElement(Dictionary<string, object> metadata, string key, JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                var values = element.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString())
                    .Where(s => !string.IsNullOrEmpty(s));

                metadata[key] = string.Join(", ", values);
            }
            else if (element.ValueKind == JsonValueKind.String)
            {
                var value = element.GetString();
                if (value != null)
                {
                    metadata[key] = value;
                }
            }
        }

        private static void ProcessObjectList(Dictionary<string, object> metadata, string key, List<object> list)
        {
            List<string> stringValues = [];

            foreach (var item in list)
            {
                if (item is JsonElement jsonElement)
                {
                    if (jsonElement.ValueKind == JsonValueKind.String)
                    {
                        var value = jsonElement.GetString();
                        if (value != null)
                        {
                            stringValues.Add(value);
                        }
                    }
                }
                else if (item is string str)
                {
                    stringValues.Add(str);
                }
            }

            if (stringValues.Count > 0)
            {
                metadata[key] = string.Join(", ", stringValues);
            }
        }

        /// <summary>
        /// Extracts metadata from a manga file
        /// </summary>
        /// <param name="filePath">The path to the manga file</param>
        /// <returns>A dictionary containing the metadata</returns>
        public async Task<Dictionary<string, object>> ExtractMetadataAsync(string filePath)
        {
            try
            {
                LogExtractingMetadata(logger, filePath);

                // Check if the file exists
                if (!File.Exists(filePath))
                {
                    LogFileNotFound(logger, filePath);
                    return [];
                }

                // Check if the file is an archive
                var extension = Path.GetExtension(filePath).ToLowerInvariant();
                if (extension != ".zip" && extension != ".cbz" && extension != ".rar" && extension != ".cbr")
                {
                    LogUnsupportedFormat(logger, extension);
                    return [];
                }

                // Open the archive and look for metadata files
                using var archive = SharpCompress.Archives.ArchiveFactory.Open(filePath);

                // Look for metadata files in the archive
                var metadataEntry = archive.Entries.FirstOrDefault(e =>
                    !e.IsDirectory &&
                    (e.Key?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true ||
                     e.Key?.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) == true ||
                     e.Key?.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) == true) &&
                    (e.Key?.Contains("metadata", StringComparison.OrdinalIgnoreCase) == true ||
                     e.Key?.Contains("info", StringComparison.OrdinalIgnoreCase) == true));

                if (metadataEntry == null)
                {
                    LogNoMetadataFound(logger, filePath);
                    return [];
                }

                // Extract the metadata file
                using var entryStream = metadataEntry.OpenEntryStream();
                var fileExtension = Path.GetExtension(metadataEntry.Key);

                // Read the metadata
                var metadata = await ReadMetadataAsync(entryStream, fileExtension);

                // Process the metadata
                var (processedMetadata, tags) = ProcessMetadataData(metadata);

                // Add tags to the metadata
                if (tags.Count > 0)
                {
                    processedMetadata[GetStringFromMetadataKey(MetadataKey.Tags)] = tags;
                }

                return processedMetadata;
            }
            catch (Exception ex)
            {
                LogMetadataExtractError(logger, filePath, ex);
                return [];
            }
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Unsupported metadata file extension: {FileExtension}")]
        static partial void LogUnsupportedMetadataExtension(ILogger logger, string fileExtension);

        [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error reading metadata from file with extension {FileExtension}")]
        static partial void LogMetadataReadError(ILogger logger, string fileExtension, Exception ex);

        [LoggerMessage(EventId = 3, Level = LogLevel.Debug, Message = "Extracting metadata from file: {FilePath}")]
        static partial void LogExtractingMetadata(ILogger logger, string filePath);

        [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "File not found: {FilePath}")]
        static partial void LogFileNotFound(ILogger logger, string filePath);

        [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Unsupported file format: {Extension}")]
        static partial void LogUnsupportedFormat(ILogger logger, string extension);

        [LoggerMessage(EventId = 6, Level = LogLevel.Debug, Message = "No metadata file found in archive: {FilePath}")]
        static partial void LogNoMetadataFound(ILogger logger, string filePath);

        [LoggerMessage(EventId = 7, Level = LogLevel.Error, Message = "Error extracting metadata from file: {FilePath}")]
        static partial void LogMetadataExtractError(ILogger logger, string filePath, Exception ex);
    }
}
