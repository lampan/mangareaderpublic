using System.Collections.Generic;

namespace MangaReaderAPI.Data.Models
{
    public class MangaRelations
    {
        public List<MangaTag>? MangaTags { get; set; }
        public List<MangaAuthor>? MangaAuthors { get; set; }
        public List<MangaArtist>? MangaArtists { get; set; }
        public List<MangaEvent>? MangaEvents { get; set; }
        public List<MangaGroup>? MangaGroups { get; set; }
        public List<MangaSeries>? MangaSeries { get; set; }
        public List<MangaMagazine>? MangaMagazines { get; set; }
        public List<MangaCharacter>? MangaCharacters { get; set; }
    }
}