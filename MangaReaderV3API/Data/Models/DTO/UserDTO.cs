using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// Data transfer object for user information
    /// </summary>
    public class UserDTO
    {
        /// <summary>
        /// The user's ID
        /// </summary>
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// The user's email
        /// </summary>
        [JsonPropertyName("email")]
        public string Email { get; set; } = string.Empty;

        /// <summary>
        /// The user's username
        /// </summary>
        [JsonPropertyName("username")]
        public string Username { get; set; } = string.Empty;

        /// <summary>
        /// The user's roles
        /// </summary>
        [JsonPropertyName("roles")]
        public List<string> Roles { get; set; } = new List<string>();
    }
}