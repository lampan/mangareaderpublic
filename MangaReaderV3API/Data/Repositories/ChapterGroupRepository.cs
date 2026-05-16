using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Repositories
{
    public class ChapterGroupRepository(AppDbContext context) : IChapterGroupRepository
    {
        #region Chapter Groups

        public async Task<MangaChapterGroupDTO?> GetGroupAsync(int groupId)
        {
            var group = await context.MangaChapterGroups
                .Include(g => g.Chapters)
                    .ThenInclude(c => c.Manga)
                .SingleOrDefaultAsync(g => g.Id == groupId);

            if (group == null) return null;

            return MapToDto(group);
        }

        public async Task<IEnumerable<MangaChapterGroupDTO>> GetAllGroupsAsync()
        {
            var groups = await context.MangaChapterGroups
                .Include(g => g.Chapters)
                    .ThenInclude(c => c.Manga)
                .OrderBy(g => g.Title)
                .ToListAsync();

            return groups.Select(MapToDto);
        }

        public async Task<MangaChapterGroup> CreateGroupAsync(string title, string? description = null)
        {
            var group = new MangaChapterGroup
            {
                Title = title,
                Description = description,
                CreatedAt = DateTimeOffset.UtcNow
            };

            context.MangaChapterGroups.Add(group);
            await context.SaveChangesAsync();
            return group;
        }

        public async Task<MangaChapterGroup?> UpdateGroupAsync(int groupId, string title, string? description = null)
        {
            var group = await context.MangaChapterGroups
                .SingleOrDefaultAsync(g => g.Id == groupId);

            if (group == null) return null;

            group.Title = title;
            group.Description = description;
            group.UpdatedAt = DateTimeOffset.UtcNow;

            await context.SaveChangesAsync();
            return group;
        }

        public async Task<bool> DeleteGroupAsync(int groupId)
        {
            var group = await context.MangaChapterGroups
                .Include(g => g.Chapters)
                .SingleOrDefaultAsync(g => g.Id == groupId);

            if (group == null) return false;

            // Chapters will be cascade deleted
            context.MangaChapterGroups.Remove(group);
            await context.SaveChangesAsync();
            return true;
        }

        #endregion

        #region Chapter Links

        public async Task<MangaChapterLink> LinkMangaAsync(int groupId, int mangaId, int chapterNumber, string? chapterTitle = null)
        {
            // Validate FK references exist
            var groupExists = await context.MangaChapterGroups.AnyAsync(g => g.Id == groupId);
            if (!groupExists)
                throw new InvalidOperationException($"Chapter group with ID {groupId} does not exist");

            var mangaExists = await context.Mangas.AnyAsync(m => m.MangaId == mangaId);
            if (!mangaExists)
                throw new InvalidOperationException($"Manga with ID {mangaId} does not exist");

            // Check if manga is already linked to this group
            var existing = await context.MangaChapterLinks
                .SingleOrDefaultAsync(l => l.ChapterGroupId == groupId && l.MangaId == mangaId);

            if (existing != null)
            {
                // Update existing link
                existing.ChapterNumber = chapterNumber;
                existing.ChapterTitle = chapterTitle;
                await context.SaveChangesAsync();
                return existing;
            }

            // Check if chapter number is already taken
            var chapterExists = await context.MangaChapterLinks
                .AnyAsync(l => l.ChapterGroupId == groupId && l.ChapterNumber == chapterNumber);

            if (chapterExists)
            {
                throw new InvalidOperationException($"Chapter number {chapterNumber} is already assigned in this group");
            }

            var link = new MangaChapterLink
            {
                ChapterGroupId = groupId,
                MangaId = mangaId,
                ChapterNumber = chapterNumber,
                ChapterTitle = chapterTitle
            };

            context.MangaChapterLinks.Add(link);
            await context.SaveChangesAsync();
            return link;
        }

        public async Task<bool> UnlinkMangaAsync(int groupId, int mangaId)
        {
            var link = await context.MangaChapterLinks
                .SingleOrDefaultAsync(l => l.ChapterGroupId == groupId && l.MangaId == mangaId);

            if (link == null) return false;

            context.MangaChapterLinks.Remove(link);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> ReorderChaptersAsync(int groupId, IEnumerable<(int MangaId, int ChapterNumber)> newOrder)
        {
            var links = await context.MangaChapterLinks
                .Where(l => l.ChapterGroupId == groupId)
                .ToListAsync();

            if (links.Count == 0) return false;

            var orderList = newOrder.ToList();

            // Validate that all manga IDs exist in the group
            var linkMangaIds = links.Select(l => l.MangaId).ToHashSet();
            var orderMangaIds = orderList.Select(o => o.MangaId).ToHashSet();

            if (!linkMangaIds.SetEquals(orderMangaIds))
            {
                throw new InvalidOperationException("Reorder list must contain exactly the same manga IDs as the group");
            }

            // Validate no duplicate chapter numbers
            var chapterNumbers = orderList.Select(o => o.ChapterNumber).ToList();
            if (chapterNumbers.Distinct().Count() != chapterNumbers.Count)
            {
                throw new InvalidOperationException("Chapter numbers must be unique");
            }

            // Use a temporary offset to avoid unique constraint violations during update
            var tempOffset = 10000;
            foreach (var link in links)
            {
                link.ChapterNumber += tempOffset;
            }
            await context.SaveChangesAsync();

            // Apply new order
            foreach (var (mangaId, chapterNumber) in orderList)
            {
                var link = links.First(l => l.MangaId == mangaId);
                link.ChapterNumber = chapterNumber;
            }

            // Update group timestamp
            var group = await context.MangaChapterGroups.SingleOrDefaultAsync(g => g.Id == groupId);
            if (group != null)
            {
                group.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await context.SaveChangesAsync();
            return true;
        }

        public async Task<MangaChapterGroupDTO?> GetGroupForMangaAsync(int mangaId)
        {
            var link = await context.MangaChapterLinks
                .Include(l => l.ChapterGroup)
                    .ThenInclude(g => g.Chapters)
                        .ThenInclude(c => c.Manga)
                .FirstOrDefaultAsync(l => l.MangaId == mangaId);

            if (link == null) return null;

            return MapToDto(link.ChapterGroup);
        }

        #endregion

        private static MangaChapterGroupDTO MapToDto(MangaChapterGroup group)
        {
            return new MangaChapterGroupDTO
            {
                Id = group.Id,
                Title = group.Title,
                Description = group.Description,
                CreatedAt = group.CreatedAt,
                Chapters = group.Chapters
                    .OrderBy(c => c.ChapterNumber)
                    .Select(c => new MangaChapterLinkDTO
                    {
                        MangaId = c.MangaId,
                        MangaTitle = c.Manga.Title ?? string.Empty,
                        ChapterNumber = c.ChapterNumber,
                        ChapterTitle = c.ChapterTitle,
                        ThumbnailPath = c.Manga.ThumbnailPath,
                        TotalPages = c.Manga.TotalPages
                    })
                    .ToList()
            };
        }
    }
}
