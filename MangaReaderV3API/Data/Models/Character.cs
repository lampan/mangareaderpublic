using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models
{
    public class Character
    {
        public int CharacterId { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        
        [JsonIgnore]
        public ICollection<MangaCharacter> MangaCharacters { get; set; } = new List<MangaCharacter>();
    }
}