namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaMetadataResult
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? OriginalTitle { get; set; }
        public string? ImageUrl { get; set; }
        public string Source { get; set; } = string.Empty;
        public double Score { get; set; }
        public string? Description { get; set; }
        public string? Url { get; set; }

        // Extended fields from external metadata providers
        public List<string>? Artists { get; set; }
        public List<string>? Characters { get; set; }
        public List<string>? Parodies { get; set; }
        public List<string>? Circles { get; set; }
        public List<string>? Tags { get; set; }
        public string? Language { get; set; }
        public string? Category { get; set; }
        public DateTime? PublishedOn { get; set; }
    }
}
