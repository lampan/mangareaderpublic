namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Allows manual grouping of related manga as chapters of a series
    /// </summary>
    public class MangaChapterGroup
    {
        public int Id { get; set; }

        /// <summary>Title of the chapter group (e.g., "My Manga Series")</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Optional description of the chapter group</summary>
        public string? Description { get; set; }

        // Audit timestamps
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        // Navigation property
        public ICollection<MangaChapterLink> Chapters { get; set; } = [];
    }
}
