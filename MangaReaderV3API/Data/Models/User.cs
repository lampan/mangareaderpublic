using Microsoft.AspNetCore.Identity;

namespace MangaReaderAPI.Data.Models
{
    public class User : IdentityUser
    {
        // Custom properties
        public ICollection<FavoriteCategory> FavoriteCategories { get; init; } = new HashSet<FavoriteCategory>();
        public ICollection<Favorite> Favorites { get; init; } = new HashSet<Favorite>();
        public ICollection<Settings> Settings { get; init; } = new HashSet<Settings>();

        // Reading tracking navigation properties
        public ICollection<UserReadingProgress>? ReadingProgress { get; set; }
        public ICollection<UserReadingSession>? ReadingSessions { get; set; }

        // JWT refresh token properties
        public string? RefreshToken { get; set; }
        public DateTime RefreshTokenExpiryTime { get; set; }

        // Soft delete properties
        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }

        // Initialize collections to ensure they're never null
    }
}