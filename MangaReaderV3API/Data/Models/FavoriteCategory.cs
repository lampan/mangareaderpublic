namespace MangaReaderAPI.Data.Models
{
    public class FavoriteCategory
    {
        public int FavoriteCategoryId { get; init; }
        public string? UserId { get; init; }
        public string? Name { get; set; }

        // Navigation properties
        public User? User { get; init; }
        public ICollection<Favorite>? Favorites { get; init; }
    }

}