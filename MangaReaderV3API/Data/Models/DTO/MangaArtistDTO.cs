namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaArtistDTO
    {
        public int MangaId { get; set; }
        public int ArtistId { get; set; }
        public string? Name { get; set; } // Include Artist's name in the DTO
        public string? Description { get; set; } // Include Artist's description in the DTO
    }
}