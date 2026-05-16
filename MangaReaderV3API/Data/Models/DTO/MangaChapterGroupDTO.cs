namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// DTO for chapter group with all linked chapters
    /// </summary>
    public class MangaChapterGroupDTO
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public List<MangaChapterLinkDTO> Chapters { get; set; } = [];
    }

    /// <summary>
    /// Request DTO for creating a chapter group
    /// </summary>
    public class CreateChapterGroupRequest
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
    }

    /// <summary>
    /// Request DTO for linking a manga to a chapter group
    /// </summary>
    public class LinkMangaToChapterRequest
    {
        public int MangaId { get; set; }
        public int ChapterNumber { get; set; }
        public string? ChapterTitle { get; set; }
    }

    /// <summary>
    /// Request DTO for reordering chapters in a group
    /// </summary>
    public class ReorderChaptersRequest
    {
        public List<ChapterOrderItem> ChapterOrder { get; set; } = [];
    }

    /// <summary>
    /// Item in chapter order list
    /// </summary>
    public class ChapterOrderItem
    {
        public int MangaId { get; set; }
        public int ChapterNumber { get; set; }
    }
}
