using System;
using System.Collections.Generic;
using System.IO;
using MangaReaderAPI.Enums;

namespace MangaReaderAPI.Utils
{
    /// <summary>
    /// Helper class for file extension operations
    /// </summary>
    public static class FileExtensionHelper
    {
        private static readonly Dictionary<string, FileExtensionType> _extensionMap = new(StringComparer.OrdinalIgnoreCase)
        {
            { ".zip", FileExtensionType.Zip },
            { ".cbz", FileExtensionType.Cbz },
            { ".rar", FileExtensionType.Rar },
            { ".cbr", FileExtensionType.Cbr },
            { ".json", FileExtensionType.Json },
            { ".yaml", FileExtensionType.Yaml },
            { ".yml", FileExtensionType.Yml },
            { ".jpg", FileExtensionType.Jpg },
            { ".jpeg", FileExtensionType.Jpeg },
            { ".png", FileExtensionType.Png },
            { ".gif", FileExtensionType.Gif },
            { ".webp", FileExtensionType.Webp },
            { ".bmp", FileExtensionType.Bmp }
        };

        private static readonly Dictionary<FileExtensionType, string> _typeToExtensionMap = new()
        {
            { FileExtensionType.Zip, ".zip" },
            { FileExtensionType.Cbz, ".cbz" },
            { FileExtensionType.Rar, ".rar" },
            { FileExtensionType.Cbr, ".cbr" },
            { FileExtensionType.Json, ".json" },
            { FileExtensionType.Yaml, ".yaml" },
            { FileExtensionType.Yml, ".yml" },
            { FileExtensionType.Jpg, ".jpg" },
            { FileExtensionType.Jpeg, ".jpeg" },
            { FileExtensionType.Png, ".png" },
            { FileExtensionType.Gif, ".gif" },
            { FileExtensionType.Webp, ".webp" },
            { FileExtensionType.Bmp, ".bmp" }
        };

        /// <summary>
        /// Gets the file extension type from a file path
        /// </summary>
        /// <param name="filePath">The file path</param>
        /// <returns>The file extension type</returns>
        public static FileExtensionType GetFileExtensionType(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return FileExtensionType.None;

            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            return _extensionMap.TryGetValue(extension, out var type) ? type : FileExtensionType.None;
        }

        /// <summary>
        /// Gets the file extension string from a file extension type
        /// </summary>
        /// <param name="type">The file extension type</param>
        /// <returns>The file extension string</returns>
        public static string GetFileExtensionString(FileExtensionType type)
        {
            return _typeToExtensionMap.TryGetValue(type, out var extension) ? extension : string.Empty;
        }

        /// <summary>
        /// Checks if a file is an archive
        /// </summary>
        /// <param name="filePath">The file path</param>
        /// <returns>True if the file is an archive</returns>
        public static bool IsArchive(string filePath)
        {
            var type = GetFileExtensionType(filePath);
            return (type & FileExtensionType.ArchiveFormats) != 0;
        }

        /// <summary>
        /// Checks if a file is a metadata file
        /// </summary>
        /// <param name="filePath">The file path</param>
        /// <returns>True if the file is a metadata file</returns>
        public static bool IsMetadataFile(string filePath)
        {
            var type = GetFileExtensionType(filePath);
            return (type & FileExtensionType.MetadataFormats) != 0;
        }

        /// <summary>
        /// Checks if a file is an image
        /// </summary>
        /// <param name="filePath">The file path</param>
        /// <returns>True if the file is an image</returns>
        public static bool IsImageFile(string filePath)
        {
            var type = GetFileExtensionType(filePath);
            return (type & FileExtensionType.ImageFormats) != 0;
        }

        /// <summary>
        /// Checks if a file extension is supported
        /// </summary>
        /// <param name="filePath">The file path</param>
        /// <returns>True if the file extension is supported</returns>
        public static bool IsSupportedExtension(string filePath)
        {
            var type = GetFileExtensionType(filePath);
            return (type & FileExtensionType.AllSupported) != 0;
        }

        /// <summary>
        /// Converts a list of file extension strings to a FileExtensionType
        /// </summary>
        /// <param name="extensions">The list of file extension strings</param>
        /// <returns>The combined FileExtensionType</returns>
        public static FileExtensionType GetFileExtensionTypes(IEnumerable<string> extensions)
        {
            var result = FileExtensionType.None;

            foreach (var extension in extensions)
            {
                if (_extensionMap.TryGetValue(extension, out var type))
                {
                    result |= type;
                }
            }

            return result;
        }
    }
}