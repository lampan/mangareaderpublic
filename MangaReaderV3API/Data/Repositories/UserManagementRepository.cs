using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Repositories;

/// <summary>
/// Repository implementation for admin user management operations
/// </summary>
public class UserManagementRepository(
    UserManager<User> userManager,
    AppDbContext context) : IUserManagementRepository
{
    private const int RecentItemsLimit = 10;

    public async Task<(List<AdminUserDTO> Users, int TotalCount)> GetUsersAsync(
        string? searchTerm,
        string? roleFilter,
        bool? lockedFilter,
        bool includeDeleted,
        int page,
        int pageSize)
    {
        var query = userManager.Users.AsQueryable();

        // Filter out soft-deleted users unless explicitly requested
        if (!includeDeleted)
        {
            query = query.Where(u => !u.IsDeleted);
        }

        // Apply search filter
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var searchLower = searchTerm.ToLower();
            query = query.Where(u =>
                (u.UserName != null && u.UserName.ToLower().Contains(searchLower)) ||
                (u.Email != null && u.Email.ToLower().Contains(searchLower)));
        }

        // Apply lockout filter
        var now = DateTimeOffset.UtcNow;
        if (lockedFilter.HasValue)
        {
            if (lockedFilter.Value)
            {
                query = query.Where(u => u.LockoutEnd != null && u.LockoutEnd > now);
            }
            else
            {
                query = query.Where(u => u.LockoutEnd == null || u.LockoutEnd <= now);
            }
        }

        // Apply role filter BEFORE pagination to get correct counts
        if (!string.IsNullOrWhiteSpace(roleFilter))
        {
            var roleEntity = await context.Roles.SingleOrDefaultAsync(r => r.Name == roleFilter);
            if (roleEntity != null)
            {
                query = query.Where(u => context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleEntity.Id));
            }
            else
            {
                // Role doesn't exist, no users can match
                return ([], 0);
            }
        }

        // Get total count before pagination
        var totalCount = await query.CountAsync();

        // Get paginated users
        var users = await query
            .OrderBy(u => u.UserName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var userIds = users.Select(u => u.Id).ToList();

        // Batch-load roles for all users in a single query (avoids N+1)
        var userRoles = await context.UserRoles
            .Where(ur => userIds.Contains(ur.UserId))
            .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, RoleName = r.Name! })
            .ToListAsync();

        var rolesByUser = userRoles
            .GroupBy(r => r.UserId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.RoleName).ToList());

        // Batch-load stats for all users in single queries (avoids N+1 per stat)
        var favoriteCounts = await context.Favorites
            .Where(f => userIds.Contains(f.UserId))
            .GroupBy(f => f.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count);

        var progressStats = await context.UserReadingProgress
            .Where(p => userIds.Contains(p.UserId))
            .GroupBy(p => p.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                Total = g.Count(),
                Completed = g.Count(p => p.IsCompleted),
                ReadingTime = g.Sum(p => p.TotalReadingTimeSeconds)
            })
            .ToDictionaryAsync(x => x.UserId, x => x);

        var ratingCounts = await context.UserMangaRatings
            .Where(r => userIds.Contains(r.UserId))
            .GroupBy(r => r.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count);

        // Build DTOs with roles and stats
        var userDtos = new List<AdminUserDTO>();

        foreach (var user in users)
        {
            var roles = rolesByUser.GetValueOrDefault(user.Id, []);

            var progress = progressStats.GetValueOrDefault(user.Id);

            userDtos.Add(new AdminUserDTO
            {
                Id = user.Id,
                Username = user.UserName ?? string.Empty,
                Email = user.Email ?? string.Empty,
                Roles = roles,
                IsLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd > now,
                LockoutEnd = user.LockoutEnd,
                IsDeleted = user.IsDeleted,
                DeletedAt = user.DeletedAt,
                FavoritesCount = favoriteCounts.GetValueOrDefault(user.Id, 0),
                ReadingProgressCount = progress?.Total ?? 0,
                CompletedMangaCount = progress?.Completed ?? 0,
                RatingsCount = ratingCounts.GetValueOrDefault(user.Id, 0),
                TotalReadingTimeSeconds = progress?.ReadingTime ?? 0
            });
        }

        return (userDtos, totalCount);
    }

    public async Task<AdminUserDetailDTO?> GetUserDetailAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        var stats = await GetUserStatsAsync(userId);
        var now = DateTimeOffset.UtcNow;

        // Get recent favorites
        var recentFavorites = await context.Favorites
            .Where(f => f.UserId == userId)
            .Include(f => f.Manga)
            .Include(f => f.FavoriteCategory)
            .OrderByDescending(f => f.DateAdded)
            .Take(RecentItemsLimit)
            .Select(f => new FavoriteSummaryDTO
            {
                MangaId = f.MangaId,
                MangaTitle = f.Manga != null ? f.Manga.Title ?? string.Empty : string.Empty,
                CategoryName = f.FavoriteCategory != null ? f.FavoriteCategory.Name : null,
                DateAdded = f.DateAdded
            })
            .ToListAsync();

        // Get recent reading progress
        var recentProgress = await context.UserReadingProgress
            .Where(p => p.UserId == userId)
            .Include(p => p.Manga)
            .OrderByDescending(p => p.LastReadAt)
            .Take(RecentItemsLimit)
            .Select(p => new ReadingProgressSummaryDTO
            {
                MangaId = p.MangaId,
                MangaTitle = p.Manga != null ? p.Manga.Title ?? string.Empty : string.Empty,
                CurrentPage = p.CurrentPage,
                TotalPages = p.Manga != null && p.Manga.TotalPages.HasValue ? p.Manga.TotalPages.Value : 0,
                IsCompleted = p.IsCompleted,
                LastReadAt = p.LastReadAt
            })
            .ToListAsync();

        // Get recent ratings
        var recentRatings = await context.UserMangaRatings
            .Where(r => r.UserId == userId)
            .Include(r => r.Manga)
            .OrderByDescending(r => r.CreatedAt)
            .Take(RecentItemsLimit)
            .Select(r => new UserRatingSummaryDTO
            {
                MangaId = r.MangaId,
                MangaTitle = r.Manga != null ? r.Manga.Title ?? string.Empty : string.Empty,
                RatingValue = r.RatingValue,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync();

        return new AdminUserDetailDTO
        {
            Id = user.Id,
            Username = user.UserName ?? string.Empty,
            Email = user.Email ?? string.Empty,
            Roles = roles.ToList(),
            IsLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd > now,
            LockoutEnd = user.LockoutEnd,
            IsDeleted = user.IsDeleted,
            DeletedAt = user.DeletedAt,
            FavoritesCount = stats.FavoritesCount,
            ReadingProgressCount = stats.ReadingProgressCount,
            CompletedMangaCount = stats.CompletedCount,
            RatingsCount = stats.RatingsCount,
            TotalReadingTimeSeconds = stats.TotalReadingTime,
            RecentFavorites = recentFavorites,
            RecentReadingProgress = recentProgress,
            RecentRatings = recentRatings
        };
    }

    public async Task<(int FavoritesCount, int ReadingProgressCount, int CompletedCount, int RatingsCount, int TotalReadingTime)> GetUserStatsAsync(string userId)
    {
        var favoritesCount = await context.Favorites.CountAsync(f => f.UserId == userId);

        var readingProgressCount = await context.UserReadingProgress.CountAsync(p => p.UserId == userId);

        var completedCount = await context.UserReadingProgress.CountAsync(p => p.UserId == userId && p.IsCompleted);

        var ratingsCount = await context.UserMangaRatings.CountAsync(r => r.UserId == userId);

        var totalReadingTime = await context.UserReadingProgress
            .Where(p => p.UserId == userId)
            .SumAsync(p => p.TotalReadingTimeSeconds);

        return (favoritesCount, readingProgressCount, completedCount, ratingsCount, totalReadingTime);
    }
}
