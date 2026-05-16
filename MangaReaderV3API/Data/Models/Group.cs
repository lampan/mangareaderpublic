namespace MangaReaderAPI.Data.Models
{
    public class Group
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public ICollection<MangaGroup> MangaGroups { get; set; } = new List<MangaGroup>();
    }
}