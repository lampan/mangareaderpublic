namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// DTO for user reading progress on a manga
    /// </summary>
    public class UserReadingProgressDTO
    {
        public int MangaId { get; set; }
        public string MangaTitle { get; set; } = string.Empty;
        public string? ThumbnailPath { get; set; }
        public int CurrentPage { get; set; }
        public int TotalPages { get; set; }
        public double ProgressPercent { get; set; }
        public bool IsCompleted { get; set; }
        public DateTimeOffset? LastReadAt { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        public int TotalReadingTimeSeconds { get; set; }
    }

    /// <summary>
    /// Request DTO for updating reading progress
    /// </summary>
    public class UpdateReadingProgressRequest
    {
        public int CurrentPage { get; set; }
        public int? SessionDurationSeconds { get; set; }
    }
}
