namespace MangaReaderAPI.Data.Models
{
    public class MangaMagazine
    {
        public int MangaId { get; set; } // Primary key
        public Manga? Manga { get; set; } // Navigation property for Manga
        public int MagazineId { get; set; } // Primary key
        public Magazine? Magazine { get; set; } // Navigation property for Magazine
    }
}