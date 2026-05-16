namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaGroupDTO
    {
        public int MangaId { get; set; }
        public int GroupId { get; set; }
        public string? Name { get; set; } // Include Group's name in the DTO

    }
}