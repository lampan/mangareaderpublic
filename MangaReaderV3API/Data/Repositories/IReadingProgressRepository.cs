using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Repositories
{
    public interface IReadingProgressRepository
    {
        // Reading Progress
        Task<UserReadingProgress?> GetProgressAsync(string userId, int mangaId);
        Task<IEnumerable<UserReadingProgressDTO>> GetAllProgressAsync(string userId, int page = 1, int pageSize = 20);
        Task<UserReadingProgress> CreateOrUpdateProgressAsync(string userId, int mangaId, int currentPage, int? sessionDurationSeconds = null);
        Task<UserReadingProgress?> MarkCompletedAsync(string userId, int mangaId);
        Task<bool> DeleteProgressAsync(string userId, int mangaId);

        // Reading Sessions
        Task<UserReadingSession> StartSessionAsync(string userId, int mangaId, int startPage);
        Task<UserReadingSession?> EndSessionAsync(string userId, int sessionId, int endPage);
        Task<IEnumerable<UserReadingSessionDTO>> GetSessionHistoryAsync(string userId, int? mangaId = null, int page = 1, int pageSize = 20);
        Task<UserReadingSession?> GetActiveSessionAsync(string userId, int mangaId);
    }
}
