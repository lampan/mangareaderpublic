namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Tracks each user's current reading position and completion status per manga
    /// </summary>
    public class UserReadingProgress
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public int MangaId { get; set; }

        // Progress tracking
        /// <summary>Last page viewed (1-based)</summary>
        public int CurrentPage { get; set; }

        /// <summary>Cumulative pages read across all sessions</summary>
        public int TotalPagesRead { get; set; }

        /// <summary>Whether the user has finished the manga</summary>
        public bool IsCompleted { get; set; }

        // Timestamps
        /// <summary>First time user opened this manga</summary>
        public DateTimeOffset? StartedAt { get; set; }

        /// <summary>Last reading session timestamp</summary>
        public DateTimeOffset? LastReadAt { get; set; }

        /// <summary>When marked as completed</summary>
        public DateTimeOffset? CompletedAt { get; set; }

        /// <summary>Computed reading time (sum of sessions) in seconds</summary>
        public int TotalReadingTimeSeconds { get; set; }

        // Navigation properties
        public User User { get; set; } = null!;
        public Manga Manga { get; set; } = null!;
    }
}
