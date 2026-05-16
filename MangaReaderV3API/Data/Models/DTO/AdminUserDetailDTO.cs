using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models.DTO;

/// <summary>
/// Extended admin user DTO with detailed activity information
/// </summary>
public class AdminUserDetailDTO : AdminUserDTO
{
    /// <summary>
    /// User's recent favorites
    /// </summary>
    [JsonPropertyName("recentFavorites")]
    public List<FavoriteSummaryDTO> RecentFavorites { get; set; } = [];

    /// <summary>
    /// User's recent reading progress entries
    /// </summary>
    [JsonPropertyName("recentReadingProgress")]
    public List<ReadingProgressSummaryDTO> RecentReadingProgress { get; set; } = [];

    /// <summary>
    /// User's recent ratings
    /// </summary>
    [JsonPropertyName("recentRatings")]
    public List<UserRatingSummaryDTO> RecentRatings { get; set; } = [];
}

/// <summary>
/// Summary of a user's favorite entry for admin viewing
/// </summary>
public class FavoriteSummaryDTO
{
    /// <summary>
    /// The manga's unique identifier
    /// </summary>
    [JsonPropertyName("mangaId")]
    public int MangaId { get; set; }

    /// <summary>
    /// Title of the favorited manga
    /// </summary>
    [JsonPropertyName("mangaTitle")]
    public string MangaTitle { get; set; } = string.Empty;

    /// <summary>
    /// Name of the favorite category (if any)
    /// </summary>
    [JsonPropertyName("categoryName")]
    public string? CategoryName { get; set; }

    /// <summary>
    /// When the manga was added to favorites
    /// </summary>
    [JsonPropertyName("dateAdded")]
    public DateTimeOffset DateAdded { get; set; }
}

/// <summary>
/// Summary of a user's reading progress for admin viewing
/// </summary>
public class ReadingProgressSummaryDTO
{
    /// <summary>
    /// The manga's unique identifier
    /// </summary>
    [JsonPropertyName("mangaId")]
    public int MangaId { get; set; }

    /// <summary>
    /// Title of the manga
    /// </summary>
    [JsonPropertyName("mangaTitle")]
    public string MangaTitle { get; set; } = string.Empty;

    /// <summary>
    /// Current page the user is on
    /// </summary>
    [JsonPropertyName("currentPage")]
    public int CurrentPage { get; set; }

    /// <summary>
    /// Total pages in the manga
    /// </summary>
    [JsonPropertyName("totalPages")]
    public int TotalPages { get; set; }

    /// <summary>
    /// Whether the user has completed reading
    /// </summary>
    [JsonPropertyName("isCompleted")]
    public bool IsCompleted { get; set; }

    /// <summary>
    /// When the user last read this manga
    /// </summary>
    [JsonPropertyName("lastReadAt")]
    public DateTimeOffset? LastReadAt { get; set; }
}

/// <summary>
/// Summary of a user's rating for admin viewing
/// </summary>
public class UserRatingSummaryDTO
{
    /// <summary>
    /// The manga's unique identifier
    /// </summary>
    [JsonPropertyName("mangaId")]
    public int MangaId { get; set; }

    /// <summary>
    /// Title of the rated manga
    /// </summary>
    [JsonPropertyName("mangaTitle")]
    public string MangaTitle { get; set; } = string.Empty;

    /// <summary>
    /// Rating value (1-5)
    /// </summary>
    [JsonPropertyName("ratingValue")]
    public int RatingValue { get; set; }

    /// <summary>
    /// When the rating was created
    /// </summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; set; }
}
