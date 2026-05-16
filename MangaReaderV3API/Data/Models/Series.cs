namespace MangaReaderAPI.Data.Models
{
    public class Series
    {
        public int SeriesId { get; set; }
        public string? Name { get; set; }
        public ICollection<MangaSeries> MangaSeries { get; set; } = new List<MangaSeries>();
    }
}