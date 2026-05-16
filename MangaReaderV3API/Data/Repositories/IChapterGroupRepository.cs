using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Repositories
{
    public interface IChapterGroupRepository
    {
        // Chapter Groups
        Task<MangaChapterGroupDTO?> GetGroupAsync(int groupId);
        Task<IEnumerable<MangaChapterGroupDTO>> GetAllGroupsAsync();
        Task<MangaChapterGroup> CreateGroupAsync(string title, string? description = null);
        Task<MangaChapterGroup?> UpdateGroupAsync(int groupId, string title, string? description = null);
        Task<bool> DeleteGroupAsync(int groupId);

        // Chapter Links
        Task<MangaChapterLink> LinkMangaAsync(int groupId, int mangaId, int chapterNumber, string? chapterTitle = null);
        Task<bool> UnlinkMangaAsync(int groupId, int mangaId);
        Task<bool> ReorderChaptersAsync(int groupId, IEnumerable<(int MangaId, int ChapterNumber)> newOrder);
        Task<MangaChapterGroupDTO?> GetGroupForMangaAsync(int mangaId);
    }
}
