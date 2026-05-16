using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models
{
    public class MangaTag
    {
        public int MangaTagId { get; set; } // Foreign key for Manga
        public int MangaId { get; set; } // Navigation property for Manga
        public int TagId { get; set; } // Foreign key for Tag

        [JsonIgnore]
        public Tag? Tag { get; set; } // Navigation property for Tag
        [JsonIgnore]
        public Manga? Manga { get; init; } // Navigation property for Manga
    }
}