using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// Response containing authentication tokens
    /// </summary>
    public class TokenResponse
    {
        /// <summary>
        /// The JWT access token
        /// </summary>
        [JsonPropertyName("accessToken")]
        public string AccessToken { get; set; } = string.Empty;

        /// <summary>
        /// The refresh token used to get a new access token
        /// </summary>
        [JsonPropertyName("refreshToken")]
        public string RefreshToken { get; set; } = string.Empty;

        /// <summary>
        /// When the access token expires (in seconds since epoch)
        /// </summary>
        [JsonPropertyName("expiresAt")]
        public long ExpiresAt { get; set; }

        /// <summary>
        /// The user's ID
        /// </summary>
        [JsonPropertyName("userId")]
        public string UserId { get; set; } = string.Empty;

        /// <summary>
        /// The user's username
        /// </summary>
        [JsonPropertyName("username")]
        public string Username { get; set; } = string.Empty;

        /// <summary>
        /// The user's email
        /// </summary>
        [JsonPropertyName("email")]
        public string Email { get; set; } = string.Empty;

        /// <summary>
        /// The user's roles
        /// </summary>
        [JsonPropertyName("roles")]
        public List<string> Roles { get; set; } = new List<string>();
    }
}