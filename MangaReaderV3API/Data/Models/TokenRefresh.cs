using System.ComponentModel.DataAnnotations;

namespace MangaReaderAPI.Data.Models
{
    public class TokenRefresh
    {
        [Required]
        public string AccessToken { get; set; } = string.Empty;

        [Required]
        public string RefreshToken { get; set; } = string.Empty;
    }
}