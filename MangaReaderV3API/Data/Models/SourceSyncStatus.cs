namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Enum for tracking the sync status of external metadata sources
    /// </summary>
    public enum SourceSyncStatus
    {
        /// <summary>Never tried to sync from this source</summary>
        NotAttempted = 0,

        /// <summary>Successfully synced metadata from this source</summary>
        Success = 1,

        /// <summary>Sync attempted but failed (network error, API error, etc.)</summary>
        Failed = 2,

        /// <summary>Source doesn't have this manga</summary>
        NotFound = 3,

        /// <summary>Some metadata synced, some failed</summary>
        PartialSuccess = 4,

        /// <summary>Manually skipped by user</summary>
        Skipped = 5
    }
}
