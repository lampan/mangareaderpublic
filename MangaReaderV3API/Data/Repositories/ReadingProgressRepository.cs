using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Data.Repositories
{
    public class ReadingProgressRepository(AppDbContext context) : IReadingProgressRepository
    {
        #region Reading Progress

        public async Task<UserReadingProgress?> GetProgressAsync(string userId, int mangaId)
        {
            return await context.UserReadingProgress
                .AsNoTracking()
                .Include(p => p.Manga)
                .SingleOrDefaultAsync(p => p.UserId == userId && p.MangaId == mangaId);
        }

        public async Task<IEnumerable<UserReadingProgressDTO>> GetAllProgressAsync(string userId, int page = 1, int pageSize = 20)
        {
            return await context.UserReadingProgress
                .AsNoTracking()
                .Where(p => p.UserId == userId)
                .Include(p => p.Manga)
                .OrderByDescending(p => p.LastReadAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new UserReadingProgressDTO
                {
                    MangaId = p.MangaId,
                    MangaTitle = p.Manga.Title ?? string.Empty,
                    ThumbnailPath = p.Manga.ThumbnailPath,
                    CurrentPage = p.CurrentPage,
                    TotalPages = p.Manga.TotalPages ?? 0,
                    ProgressPercent = p.Manga.TotalPages > 0
                        ? Math.Round((double)p.CurrentPage / p.Manga.TotalPages.Value * 100, 1)
                        : 0,
                    IsCompleted = p.IsCompleted,
                    LastReadAt = p.LastReadAt,
                    StartedAt = p.StartedAt,
                    TotalReadingTimeSeconds = p.TotalReadingTimeSeconds
                })
                .ToListAsync();
        }

        public async Task<UserReadingProgress> CreateOrUpdateProgressAsync(string userId, int mangaId, int currentPage, int? sessionDurationSeconds = null)
        {
            var progress = await context.UserReadingProgress
                .SingleOrDefaultAsync(p => p.UserId == userId && p.MangaId == mangaId);

            var now = DateTimeOffset.UtcNow;

            if (progress == null)
            {
                progress = new UserReadingProgress
                {
                    UserId = userId,
                    MangaId = mangaId,
                    CurrentPage = currentPage,
                    TotalPagesRead = currentPage,
                    StartedAt = now,
                    LastReadAt = now,
                    TotalReadingTimeSeconds = sessionDurationSeconds ?? 0
                };
                context.UserReadingProgress.Add(progress);
            }
            else
            {
                // Track pages read (only count forward progress)
                if (currentPage > progress.CurrentPage)
                {
                    progress.TotalPagesRead += (currentPage - progress.CurrentPage);
                }

                progress.CurrentPage = currentPage;
                progress.LastReadAt = now;

                if (sessionDurationSeconds.HasValue)
                {
                    progress.TotalReadingTimeSeconds += sessionDurationSeconds.Value;
                }
            }

            await context.SaveChangesAsync();
            return progress;
        }

        public async Task<UserReadingProgress?> MarkCompletedAsync(string userId, int mangaId)
        {
            var progress = await context.UserReadingProgress
                .SingleOrDefaultAsync(p => p.UserId == userId && p.MangaId == mangaId);

            if (progress == null) return null;

            progress.IsCompleted = true;
            progress.CompletedAt = DateTimeOffset.UtcNow;

            await context.SaveChangesAsync();
            return progress;
        }

        public async Task<bool> DeleteProgressAsync(string userId, int mangaId)
        {
            var progress = await context.UserReadingProgress
                .SingleOrDefaultAsync(p => p.UserId == userId && p.MangaId == mangaId);

            if (progress == null) return false;

            context.UserReadingProgress.Remove(progress);
            await context.SaveChangesAsync();
            return true;
        }

        #endregion

        #region Reading Sessions

        public async Task<UserReadingSession> StartSessionAsync(string userId, int mangaId, int startPage)
        {
            var session = new UserReadingSession
            {
                UserId = userId,
                MangaId = mangaId,
                StartPage = startPage,
                EndPage = startPage,
                PagesRead = 0,
                StartedAt = DateTimeOffset.UtcNow
            };

            context.UserReadingSessions.Add(session);
            await context.SaveChangesAsync();
            return session;
        }

        public async Task<UserReadingSession?> EndSessionAsync(string userId, int sessionId, int endPage)
        {
            var session = await context.UserReadingSessions
                .SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);

            if (session == null || session.EndedAt.HasValue) return null;

            var now = DateTimeOffset.UtcNow;
            session.EndPage = endPage;
            session.EndedAt = now;
            session.DurationSeconds = (int)(now - session.StartedAt).TotalSeconds;
            session.PagesRead = Math.Abs(endPage - session.StartPage);

            try
            {
                await context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // Session was already ended by another request (TOCTOU race)
                return null;
            }

            return session;
        }

        public async Task<IEnumerable<UserReadingSessionDTO>> GetSessionHistoryAsync(string userId, int? mangaId = null, int page = 1, int pageSize = 20)
        {
            var query = context.UserReadingSessions
                .AsNoTracking()
                .Where(s => s.UserId == userId);

            if (mangaId.HasValue)
            {
                query = query.Where(s => s.MangaId == mangaId.Value);
            }

            return await query
                .Include(s => s.Manga)
                .OrderByDescending(s => s.StartedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(s => new UserReadingSessionDTO
                {
                    Id = s.Id,
                    MangaId = s.MangaId,
                    MangaTitle = s.Manga.Title ?? string.Empty,
                    ThumbnailPath = s.Manga.ThumbnailPath,
                    StartPage = s.StartPage,
                    EndPage = s.EndPage,
                    PagesRead = s.PagesRead,
                    StartedAt = s.StartedAt,
                    EndedAt = s.EndedAt,
                    DurationSeconds = s.DurationSeconds
                })
                .ToListAsync();
        }

        public async Task<UserReadingSession?> GetActiveSessionAsync(string userId, int mangaId)
        {
            return await context.UserReadingSessions
                .AsNoTracking()
                .Where(s => s.UserId == userId && s.MangaId == mangaId && s.EndedAt == null)
                .OrderByDescending(s => s.StartedAt)
                .FirstOrDefaultAsync();
        }

        #endregion
    }
}
