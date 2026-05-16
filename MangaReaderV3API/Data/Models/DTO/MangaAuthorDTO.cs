namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaAuthorDTO
    {
        public int MangaId { get; set; }
        public int AuthorId { get; set; }
        public string? Name { get; set; } // Include Author's name in the DTO
        public string? Description { get; set; } // Include Author's description in the DTO
    }
}