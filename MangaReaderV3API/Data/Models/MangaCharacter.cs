using System.Text.Json.Serialization;

namespace MangaReaderAPI.Data.Models
{
    public class MangaCharacter
    {
        public int MangaCharacterId { get; set; }
        public int MangaId { get; set; }
        public int CharacterId { get; set; }

        [JsonIgnore]
        public Manga? Manga { get; set; }
        
        [JsonIgnore]
        public Character? Character { get; set; }
    }
}