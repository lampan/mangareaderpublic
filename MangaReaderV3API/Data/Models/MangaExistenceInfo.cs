namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Represents the result of checking if a manga already exists in the database.
    /// This DTO combines multiple existence check scenarios into a single query result.
    /// </summary>
    public record MangaExistenceInfo
    {
        /// <summary>
        /// The ID of the existing manga.
        /// </summary>
        public int MangaId { get; init; }

        /// <summary>
        /// The current file path of the existing manga.
        /// </summary>
        public string ExistingFilePath { get; init; } = string.Empty;

        /// <summary>
        /// The file hash of the existing manga.
        /// </summary>
        public string ExistingFileHash { get; init; } = string.Empty;

        /// <summary>
        /// The thumbnail path of the existing manga (null if no thumbnail).
        /// </summary>
        public string? ThumbnailPath { get; set; }

        /// <summary>
        /// The ID of the category this manga belongs to (null if not categorized).
        /// </summary>
        public int? CategoryId { get; set; }

        /// <summary>
        /// The file size of the existing manga in bytes.
        /// </summary>
        public long ExistingFileSize { get; init; }

        /// <summary>
        /// The last modified date of the existing manga file.
        /// </summary>
        public DateTimeOffset? ExistingLastModified { get; init; }

        /// <summary>
        /// The reason why this manga was matched.
        /// </summary>
        public MangaExistenceReason Reason { get; set; }
    }

    /// <summary>
    /// Indicates why a manga was matched during an existence check.
    /// </summary>
    public enum MangaExistenceReason
    {
        /// <summary>
        /// Both the file hash and file path match (exact duplicate).
        /// </summary>
        ExactMatch,

        /// <summary>
        /// The file path matches but the hash is different (file was modified).
        /// </summary>
        SamePathDifferentHash,

        /// <summary>
        /// The file hash matches but the path is different (file was moved or renamed).
        /// </summary>
        SameHashDifferentPath,

        /// <summary>
        /// Sentinel value for cached "not found" results.
        /// </summary>
        NotFound
    }
}