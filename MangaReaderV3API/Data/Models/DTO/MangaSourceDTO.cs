namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// DTO for manga external source tracking
    /// </summary>
    public class MangaSourceDTO
    {
        public int Id { get; set; }
        public string SourceName { get; set; } = string.Empty;
        public string? SourceId { get; set; }
        public string? SourceUrl { get; set; }
        public string SyncStatus { get; set; } = string.Empty;
        public DateTimeOffset? LastSyncAttempt { get; set; }
        public string? SyncError { get; set; }
        public bool MetadataApplied { get; set; }
    }

    /// <summary>
    /// Request DTO for adding a new source to a manga
    /// </summary>
    public class AddMangaSourceRequest
    {
        public string SourceName { get; set; } = string.Empty;
        public string? SourceId { get; set; }
        public string? SourceUrl { get; set; }
    }

    /// <summary>
    /// Request DTO for updating source sync status
    /// </summary>
    public class UpdateSourceSyncRequest
    {
        public string SyncStatus { get; set; } = string.Empty;
        public string? SyncError { get; set; }
        public bool MetadataApplied { get; set; }
    }
}
