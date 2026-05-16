namespace MangaReaderAPI.Data.Models
{
    /// <summary>
    /// Links manga to chapter groups with ordering
    /// </summary>
    public class MangaChapterLink
    {
        public int Id { get; set; }
        public int ChapterGroupId { get; set; }
        public int MangaId { get; set; }

        /// <summary>Order within the group (1, 2, 3...)</summary>
        public int ChapterNumber { get; set; }

        /// <summary>Optional title override for this chapter</summary>
        public string? ChapterTitle { get; set; }

        // Navigation properties
        public MangaChapterGroup ChapterGroup { get; set; } = null!;
        public Manga Manga { get; set; } = null!;
    }
}
