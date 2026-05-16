namespace MangaReaderAPI.Data.Models
{
    public class Favorite
    {
        public int FavoriteId { get; set; }
        public int FavoriteCategoryId { get; set; }
        public required string UserId { get; set; }
        public int MangaId { get; set; }
        public DateTimeOffset DateAdded { get; set; }
        public DateTimeOffset DateUpdated { get; set; }


        // Navigation properties
        public User? User { get; init; }
        public FavoriteCategory? FavoriteCategory { get; init; }
        public Manga? Manga { get; init; }
    }
}