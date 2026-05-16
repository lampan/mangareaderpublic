namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaPageDto
    {
        public int MangaPageId { get; set; }
        public int MangaId { get; set; }
        public string? PageImagePath { get; set; }
        public string? ThumbnailImagePath { get; set; }
        public int? PageNumber { get; set; }
    }
}