namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// Request model for filtered, paginated job history search
    /// </summary>
    public class JobHistoryFilterRequest
    {
        /// <summary>
        /// Text search (searches ReferenceName, Details, JobName)
        /// </summary>
        public string? SearchText { get; set; }

        /// <summary>
        /// Filter by status (exact match: Started, Completed, Failed)
        /// </summary>
        public string? Status { get; set; }

        /// <summary>
        /// Filter by job type (exact match)
        /// </summary>
        public string? JobType { get; set; }

        /// <summary>
        /// Sort field: "startedAt", "durationMs", "jobName", "status" (default: "startedAt")
        /// </summary>
        public string SortBy { get; set; } = "startedAt";

        /// <summary>
        /// Sort in descending order (default: true)
        /// </summary>
        public bool Descending { get; set; } = true;

        /// <summary>
        /// Page number (1-based, default: 1)
        /// </summary>
        public int PageNumber { get; set; } = 1;

        /// <summary>
        /// Page size (default: 50, max: 200)
        /// </summary>
        public int PageSize { get; set; } = 50;
    }
}
