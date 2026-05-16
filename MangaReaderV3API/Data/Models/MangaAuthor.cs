using System.Text.Json.Serialization;
using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Data.Models
{
    public class MangaAuthor
    {
        public int MangaAuthorId { get; set; }
        public int MangaId { get; set; }
        public int AuthorId { get; set; }

        [JsonIgnore]
        public Manga? Manga { get; init; }
        [JsonIgnore]
        public Author? Author { get; init; }
    }
}