namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaTagDto
    {
        public int MangaTagId { get; set; }
        public int MangaId { get; set; }
        public int TagId { get; set; }
        public string? TagName { get; set; } // Include Tag's name in the DTO
        public string? Prefix { get; set; }
    }
}