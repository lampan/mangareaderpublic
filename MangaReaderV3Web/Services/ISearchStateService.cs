using MangaReaderV3Web.Generated;

namespace MangaReaderV3Web.Services
{
    public interface ISearchStateService
    {
        string SearchTerm { get; set; }
        List<int> SelectedTagIds { get; set; }
        int PageNumber { get; set; }
        int PageSize { get; set; }
        string SortBy { get; set; }
        bool Descending { get; set; }
        bool IsInitialized { get; set; }
        void Reset();
    }
}
