namespace MangaReaderAPI.Data.Models
{
    public class Settings
    {
        public int SettingsId { get; init; }
        public string? MangaLocation { get; init; }
        public string? ThumbnailLocation { get; init; }
        public string? User { get; init; }

    }
}