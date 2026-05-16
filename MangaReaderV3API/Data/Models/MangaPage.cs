using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models
{
    public class MangaPage
    {
        public int MangaPageId { get; init; }
        public int MangaId { get; init; }
        public string? PageImagePath { get; init; }
        public string? ThumbnailImagePath { get; set; }
        public int PageNumber { get; init; }

        [JsonIgnore]
        public Manga? Manga { get; init; }
    }
}