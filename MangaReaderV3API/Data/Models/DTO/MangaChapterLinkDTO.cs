namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// DTO for a manga linked as a chapter in a group
    /// </summary>
    public class MangaChapterLinkDTO
    {
        public int MangaId { get; set; }
        public string MangaTitle { get; set; } = string.Empty;
        public int ChapterNumber { get; set; }
        public string? ChapterTitle { get; set; }
        public string? ThumbnailPath { get; set; }
        public int? TotalPages { get; set; }
    }
}
