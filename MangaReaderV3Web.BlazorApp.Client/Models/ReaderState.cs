using MangaReaderV3Web.Generated;

namespace MangaReaderV3Web.BlazorApp.Client.Models
{
    public class ReaderState
    {
        public bool IsMangaLoading { get; set; } = true;
        public bool IsPageLoading { get; set; } = true;
        public bool ShowUI { get; set; }
        public int TotalPages { get; set; } = 0;
        public int DisplayPageNumber { get; set; } = 1;
        public MangaDTO? Manga { get; set; }
        public ICollection<PageInfo>? PageList { get; set; }
        public UserDisplaySettings Settings { get; set; } = new();

        public void UpdateFromSettings(UserDisplaySettings settings)
        {
            Settings = settings;
        }
    }
}
