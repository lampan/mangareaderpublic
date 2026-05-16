namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Tracks individual reading sessions for history and analytics
    /// </summary>
    public class UserReadingSession
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public int MangaId { get; set; }

        // Session details
        /// <summary>Page number when session started</summary>
        public int StartPage { get; set; }

        /// <summary>Page number when session ended</summary>
        public int EndPage { get; set; }

        /// <summary>Pages viewed during this session</summary>
        public int PagesRead { get; set; }

        // Timestamps
        public DateTimeOffset StartedAt { get; set; }

        /// <summary>Null if session is still active</summary>
        public DateTimeOffset? EndedAt { get; set; }

        /// <summary>Calculated on session end</summary>
        public int DurationSeconds { get; set; }

        // Navigation properties
        public User User { get; set; } = null!;
        public Manga Manga { get; set; } = null!;

        [System.ComponentModel.DataAnnotations.Schema.Column("xmin")]
        [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
        public uint Version { get; set; }
    }
}
