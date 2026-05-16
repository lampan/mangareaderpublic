namespace MangaReaderAPI.Data.Models
{
    public class Artist
    {
        public int ArtistId { get; init; }
        public string? Name { get; init; }
        public string? Description { get; init; }
        public ICollection<MangaArtist> MangaArtists { get; init; } = new List<MangaArtist>();
    }
}