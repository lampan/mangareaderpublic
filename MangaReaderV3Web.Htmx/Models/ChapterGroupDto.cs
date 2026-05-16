namespace MangaReaderV3Web.Htmx.Models;

public class MangaChapterGroupDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<MangaChapterLinkDto> Chapters { get; set; } = [];
}

public class MangaChapterLinkDto
{
    public int MangaId { get; set; }
    public string MangaTitle { get; set; } = string.Empty;
    public int ChapterNumber { get; set; }
    public string? ChapterTitle { get; set; }
    public string? ThumbnailPath { get; set; }
    public int? TotalPages { get; set; }
}
