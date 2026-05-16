namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaEventDTO
    {
        public int MangaId { get; set; }
        public int EventId { get; set; }
        public string? Name { get; set; } // Include Event's name in the DTO
        public string? Description { get; set; } // Include Event's description in the DTO
    }
}