namespace MangaReaderAPI.Data.Models
{
    public class Magazine
    {
        public int MagazineId { get; set; } // Primary key
        public string? Name { get; set; } // Name of the magazine
        public string? Description { get; set; } // Description or summary
        public ICollection<MangaMagazine> MangaMagazines { get; set; } = new List<MangaMagazine>(); // Navigation property for MangaMagazines
    }
}