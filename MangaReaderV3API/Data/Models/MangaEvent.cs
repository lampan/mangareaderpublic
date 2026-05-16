namespace MangaReaderAPI.Data.Models
{
    public class MangaEvent
    {
        public int MangaId { get; set; } // Primary key
        public Manga? Manga { get; set; } // Navigation property for Manga
        public int EventId { get; set; } // Foreign key for Event
        public Event? Event { get; set; } // Navigation property for Event
    }
}