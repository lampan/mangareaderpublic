namespace MangaReaderV3Web.Htmx.Models;

public class AdvancedSearchRequest
{
    public string? Query { get; set; }
    public string? Term { get; set; }
    public List<int>? TagIds { get; set; }
    public List<int>? CategoryIds { get; set; }
    public List<int>? AuthorIds { get; set; }
    public List<int>? ArtistIds { get; set; }
    public List<int>? SeriesIds { get; set; }
    public string? Language { get; set; }
    public string? SortBy { get; set; }
    public bool Descending { get; set; } = true;
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 24;
}
