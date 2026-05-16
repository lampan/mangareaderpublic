using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MangaReaderAPI.Data.Models;

[Table("UserMangaRatings")]
public class UserMangaRating
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int MangaId { get; set; }

    [ForeignKey(nameof(MangaId))]
    public Manga? Manga { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    // We don't have a User entity in this context usually (handled by Identity), 
    // but we store the ID.

    [Range(1, 5)]
    public int RatingValue { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
