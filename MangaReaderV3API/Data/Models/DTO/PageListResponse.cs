namespace MangaReaderAPI.Data.Models.DTO;

public class PageListResponse
{
    public int MangaId { get; set; }
    public int TotalPages { get; set; }
    public List<PageInfo> Pages { get; set; } = [];
}

public class PageInfo
{
    public int PageNumber { get; set; }
    public string? FileName { get; set; }
}
