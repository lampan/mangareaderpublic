using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models.DTO;

/// <summary>
/// Data transfer object for admin user listing with activity statistics
/// </summary>
public class AdminUserDTO
{
    /// <summary>
    /// User's unique identifier
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// User's username
    /// </summary>
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// User's email address
    /// </summary>
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// List of roles assigned to the user
    /// </summary>
    [JsonPropertyName("roles")]
    public List<string> Roles { get; set; } = [];

    /// <summary>
    /// Whether the user account is currently locked out
    /// </summary>
    [JsonPropertyName("isLockedOut")]
    public bool IsLockedOut { get; set; }

    /// <summary>
    /// When the lockout ends (null if not locked or permanent)
    /// </summary>
    [JsonPropertyName("lockoutEnd")]
    public DateTimeOffset? LockoutEnd { get; set; }

    /// <summary>
    /// Whether the user has been soft-deleted
    /// </summary>
    [JsonPropertyName("isDeleted")]
    public bool IsDeleted { get; set; }

    /// <summary>
    /// When the user was soft-deleted
    /// </summary>
    [JsonPropertyName("deletedAt")]
    public DateTimeOffset? DeletedAt { get; set; }

    // Activity statistics

    /// <summary>
    /// Number of manga the user has favorited
    /// </summary>
    [JsonPropertyName("favoritesCount")]
    public int FavoritesCount { get; set; }

    /// <summary>
    /// Number of manga the user has reading progress on
    /// </summary>
    [JsonPropertyName("readingProgressCount")]
    public int ReadingProgressCount { get; set; }

    /// <summary>
    /// Number of manga the user has completed reading
    /// </summary>
    [JsonPropertyName("completedMangaCount")]
    public int CompletedMangaCount { get; set; }

    /// <summary>
    /// Number of ratings the user has given
    /// </summary>
    [JsonPropertyName("ratingsCount")]
    public int RatingsCount { get; set; }

    /// <summary>
    /// Total reading time in seconds across all sessions
    /// </summary>
    [JsonPropertyName("totalReadingTimeSeconds")]
    public int TotalReadingTimeSeconds { get; set; }
}
