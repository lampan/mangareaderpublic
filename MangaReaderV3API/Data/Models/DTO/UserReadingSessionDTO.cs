namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// DTO for user reading session history
    /// </summary>
    public class UserReadingSessionDTO
    {
        public int Id { get; set; }
        public int MangaId { get; set; }
        public string MangaTitle { get; set; } = string.Empty;
        public string? ThumbnailPath { get; set; }
        public int StartPage { get; set; }
        public int EndPage { get; set; }
        public int PagesRead { get; set; }
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset? EndedAt { get; set; }
        public int DurationSeconds { get; set; }
    }

    /// <summary>
    /// Request DTO for starting a reading session
    /// </summary>
    public class StartReadingSessionRequest
    {
        public int StartPage { get; set; }
    }

    /// <summary>
    /// Request DTO for ending a reading session
    /// </summary>
    public class EndReadingSessionRequest
    {
        public int EndPage { get; set; }
    }
}
