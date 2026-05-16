namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaSearchDto
    {
        public int MangaId { get; set; }
        public string? Title { get; set; } = null!;
        public string? Description { get; set; }
        public DateTimeOffset DateAdded { get; set; }
        public DateTimeOffset DateUpdated { get; set; }
        public List<MangaTagDto>? MangaTags { get; set; }
    }
}