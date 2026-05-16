using System;
using System.Collections.Generic;
using MangaReaderAPI.Enums;

namespace MangaReaderAPI.Utils
{
    /// <summary>
    /// Helper class for metadata key operations
    /// </summary>
    public static class MetadataKeyHelper
    {
        private static readonly Dictionary<string, MetadataKeyType> _keyMap = new(StringComparer.OrdinalIgnoreCase)
        {
            { "artist", MetadataKeyType.Artist },
            { "circle", MetadataKeyType.Circle },
            { "parody", MetadataKeyType.Parody },
            { "authors", MetadataKeyType.Authors },
            { "characters", MetadataKeyType.Characters },
            { "group", MetadataKeyType.Group },
            { "event", MetadataKeyType.Event },
            { "series", MetadataKeyType.Series },
            { "magazine", MetadataKeyType.Magazine },
            { "title", MetadataKeyType.Title },
            { "sourceurl", MetadataKeyType.SourceUrl },
            { "url", MetadataKeyType.Url },
            { "publisher", MetadataKeyType.Publisher },
            { "description", MetadataKeyType.Description },
            { "language", MetadataKeyType.Language },
            { "source", MetadataKeyType.Source },
            { "viewcount", MetadataKeyType.ViewCount },
            { "searchcount", MetadataKeyType.SearchCount },
            { "lastviewed", MetadataKeyType.LastViewed },
            { "lastsearched", MetadataKeyType.LastSearched },
            { "tags", MetadataKeyType.Tags }
        };

        /// <summary>
        /// Gets the metadata key type from a string
        /// </summary>
        /// <param name="key">The key string</param>
        /// <returns>The metadata key type, or null if not found</returns>
        public static MetadataKeyType? GetMetadataKeyFromString(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;

            if (_keyMap.TryGetValue(key, out var keyType))
                return keyType;

            if (Enum.TryParse<MetadataKeyType>(key, true, out var result))
                return result;

            return null;
        }

        /// <summary>
        /// Gets the string representation of a metadata key type
        /// </summary>
        /// <param name="keyType">The metadata key type</param>
        /// <returns>The string representation</returns>
        public static string GetStringFromMetadataKey(MetadataKeyType keyType)
        {
            return keyType.ToString().ToLowerInvariant();
        }

        /// <summary>
        /// Checks if a metadata key is a list type
        /// </summary>
        /// <param name="keyType">The metadata key type</param>
        /// <returns>True if the key is a list type</returns>
        public static bool IsListType(MetadataKeyType keyType)
        {
            return keyType switch
            {
                MetadataKeyType.Artist => true,
                MetadataKeyType.Circle => true,
                MetadataKeyType.Parody => true,
                MetadataKeyType.Authors => true,
                MetadataKeyType.Characters => true,
                MetadataKeyType.Group => true,
                MetadataKeyType.Event => true,
                MetadataKeyType.Series => true,
                MetadataKeyType.Tags => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a metadata key is a string type
        /// </summary>
        /// <param name="keyType">The metadata key type</param>
        /// <returns>True if the key is a string type</returns>
        public static bool IsStringType(MetadataKeyType keyType)
        {
            return keyType switch
            {
                MetadataKeyType.Title => true,
                MetadataKeyType.SourceUrl => true,
                MetadataKeyType.Url => true,
                MetadataKeyType.Publisher => true,
                MetadataKeyType.Description => true,
                MetadataKeyType.Language => true,
                MetadataKeyType.Source => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a metadata key is a numeric type
        /// </summary>
        /// <param name="keyType">The metadata key type</param>
        /// <returns>True if the key is a numeric type</returns>
        public static bool IsNumericType(MetadataKeyType keyType)
        {
            return keyType switch
            {
                MetadataKeyType.ViewCount => true,
                MetadataKeyType.SearchCount => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a metadata key is a date type
        /// </summary>
        /// <param name="keyType">The metadata key type</param>
        /// <returns>True if the key is a date type</returns>
        public static bool IsDateType(MetadataKeyType keyType)
        {
            return keyType switch
            {
                MetadataKeyType.LastViewed => true,
                MetadataKeyType.LastSearched => true,
                _ => false
            };
        }
    }
}