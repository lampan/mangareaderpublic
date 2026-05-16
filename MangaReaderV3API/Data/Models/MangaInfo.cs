namespace MangaReaderAPI.Data.Models;

public class MangaInfo
{
    public Manga? Manga { get; set; }
    public List<string>? TagNames { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
}