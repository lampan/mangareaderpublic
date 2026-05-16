namespace MangaReaderV3Web.Htmx.Models;

public class MangaDto
{
    public int MangaId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Publisher { get; set; }
    public string? Language { get; set; }
    public int TotalPages { get; set; }
    public string? ThumbnailPath { get; set; }
    public double? Rating { get; set; }
    public int ViewCount { get; set; }
    public DateTimeOffset DateAdded { get; set; }
    public DateTimeOffset? LastViewed { get; set; }
    public int? CategoryId { get; set; }
    public CategoryDto? Category { get; set; }
    public List<MangaTagDto> MangaTags { get; set; } = [];
    public List<MangaAuthorDto> MangaAuthors { get; set; } = [];
    public List<MangaArtistDto> MangaArtists { get; set; } = [];
    public List<MangaSeriesDto> MangaSeries { get; set; } = [];
    public List<string> Parodies { get; set; } = [];
    public List<string> Characters { get; set; } = [];
    public List<MangaEventDto> MangaEvents { get; set; } = [];
    public List<MangaGroupDto> MangaGroups { get; set; } = [];
}

public class MangaTagDto
{
    public int TagId { get; set; }
    public string TagName { get; set; } = string.Empty;
    public string? Prefix { get; set; }
}

public class MangaAuthorDto
{
    public int AuthorId { get; set; }
    public string AuthorName { get; set; } = string.Empty;
}

public class MangaArtistDto
{
    public int ArtistId { get; set; }
    public string ArtistName { get; set; } = string.Empty;
}

public class MangaSeriesDto
{
    public int SeriesId { get; set; }
    public string SeriesName { get; set; } = string.Empty;
}

public class MangaEventDto
{
    public int EventId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class MangaGroupDto
{
    public int GroupId { get; set; }
    public string Name { get; set; } = string.Empty;
}
