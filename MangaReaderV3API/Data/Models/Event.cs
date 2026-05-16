namespace MangaReaderAPI.Data.Models
{
    public class Event
    {
        public int EventId { get; set; } // Primary key
        public string? Name { get; set; } // Name of the event
        public string? Description { get; set; } // Description or summary of the event
        public ICollection<MangaEvent> MangaEvents { get; set; } = new List<MangaEvent>(); // Navigation property for MangaEvents
    }
}