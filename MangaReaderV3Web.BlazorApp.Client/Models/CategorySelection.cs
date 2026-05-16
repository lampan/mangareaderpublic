namespace MangaReaderV3Web.BlazorApp.Client.Models
{
    public class CategorySelection
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsSelected { get; set; }
        public int Level { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset LastModified { get; set; }
    }
}
