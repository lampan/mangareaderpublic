using MangaReaderV3Web.Generated;

namespace MangaReaderV3Web.Services
{
    public class SearchStateService : ISearchStateService
    {
        public string SearchTerm { get; set; } = string.Empty;
        public List<int> SelectedTagIds { get; set; } = new List<int>();
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public string SortBy { get; set; } = "lastModified_desc";
        public bool Descending { get; set; } = true;
        public bool IsInitialized { get; set; }

        public void Reset()
        {
            SearchTerm = string.Empty;
            SelectedTagIds.Clear();
            PageNumber = 1;
            PageSize = 20;
            IsInitialized = false;
            SortBy = "lastModified_desc";
            Descending = true;
        }
    }
}
