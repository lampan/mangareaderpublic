namespace MangaReaderAPI.Data.Models
{
    public class MangaSeries
    {
        public int MangaId { get; set; }
        public Manga? Manga { get; set; }
        public int SeriesId { get; set; }
        public Series? Series { get; set; }

    }
}