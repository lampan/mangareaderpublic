using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models.DTO;

/// <summary>
/// Request DTO for updating user roles
/// </summary>
public class UpdateUserRolesRequest
{
    /// <summary>
    /// List of roles to assign to the user
    /// </summary>
    [JsonPropertyName("roles")]
    public List<string> Roles { get; set; } = [];
}
