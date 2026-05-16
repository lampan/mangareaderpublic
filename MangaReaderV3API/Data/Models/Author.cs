using System.Collections.Generic;

namespace MangaReaderAPI.Data.Models
{
    public class Author
    {
        public int AuthorId { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public ICollection<MangaAuthor> MangaAuthors { get; set; } = new List<MangaAuthor>();
    }
}