namespace MangaReaderAPI.Data.Models
{
    public class MangaArtist
    {
        public int MangaId { get; set; }
        public Manga? Manga { get; set; }
        public int ArtistId { get; set; }
        public Artist? Artist { get; set; }
    }
}