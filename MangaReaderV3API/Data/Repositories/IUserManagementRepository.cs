using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Repositories;

/// <summary>
/// Repository interface for admin user management operations
/// </summary>
public interface IUserManagementRepository
{
    /// <summary>
    /// Gets a paginated list of users with optional filtering
    /// </summary>
    /// <param name="searchTerm">Search term for username or email</param>
    /// <param name="roleFilter">Filter by role name</param>
    /// <param name="lockedFilter">Filter by locked status</param>
    /// <param name="includeDeleted">Include soft-deleted users</param>
    /// <param name="page">Page number (1-based)</param>
    /// <param name="pageSize">Number of items per page</param>
    /// <returns>List of users and total count</returns>
    Task<(List<AdminUserDTO> Users, int TotalCount)> GetUsersAsync(
        string? searchTerm,
        string? roleFilter,
        bool? lockedFilter,
        bool includeDeleted,
        int page,
        int pageSize);

    /// <summary>
    /// Gets detailed user information including recent activity
    /// </summary>
    /// <param name="userId">User's unique identifier</param>
    /// <returns>User details or null if not found</returns>
    Task<AdminUserDetailDTO?> GetUserDetailAsync(string userId);

    /// <summary>
    /// Gets user activity statistics
    /// </summary>
    /// <param name="userId">User's unique identifier</param>
    /// <returns>Statistics tuple with favorites, reading progress, completed, ratings, and reading time</returns>
    Task<(int FavoritesCount, int ReadingProgressCount, int CompletedCount, int RatingsCount, int TotalReadingTime)> GetUserStatsAsync(string userId);
}
