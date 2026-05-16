namespace MangaReaderV3Web.Htmx.Models;

public class SearchSuggestionDto
{
    public string Type { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Prefix { get; set; }
    public string SearchTerm { get; set; } = string.Empty;
    public int? Count { get; set; }
}
