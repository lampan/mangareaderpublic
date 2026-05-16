using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models
{
    public class Tag
    {
        public int TagId { get; set; } // Primary key
        public string? TagName { get; set; } // Name of the tag
        public string? Description { get; init; } // Description or summary of the tag
        public string? Prefix { get; set; } // Indicates the category of the tag

        [JsonIgnore]
        public ICollection<MangaTag> MangaTags { get; init; } = new List<MangaTag>(); // Many-to-many relationship with Manga
    }
}