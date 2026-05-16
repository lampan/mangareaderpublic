namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Tracks metadata sync status per external source (AniList, MangaDex, etc.)
    /// </summary>
    public class MangaSource
    {
        public int Id { get; set; }
        public int MangaId { get; set; }

        // Source identification
        /// <summary>Source name, e.g., "AniList", "MangaDex"</summary>
        public string SourceName { get; set; } = string.Empty;

        /// <summary>ID of the manga on the external source</summary>
        public string? SourceId { get; set; }

        /// <summary>Full URL to the manga on the external source</summary>
        public string? SourceUrl { get; set; }

        // Sync status
        public SourceSyncStatus SyncStatus { get; set; }

        /// <summary>Last time we attempted to sync from this source</summary>
        public DateTimeOffset? LastSyncAttempt { get; set; }

        /// <summary>Error message if sync failed</summary>
        public string? SyncError { get; set; }

        /// <summary>Whether metadata from this source was applied to the manga</summary>
        public bool MetadataApplied { get; set; }

        // Audit timestamps
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        // Navigation property
        public Manga Manga { get; set; } = null!;
    }
}
