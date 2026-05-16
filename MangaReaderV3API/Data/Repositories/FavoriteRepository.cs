using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Repositories
{
    public class FavoriteRepository(AppDbContext context) : IFavoriteRepository
    {
        public async Task<IEnumerable<FavoriteCategory>> GetCategoriesAsync(string userId)
        {
            return await context.FavoriteCategories
                .AsNoTracking()
                .Where(fc => fc.UserId == userId)
                .OrderBy(fc => fc.Name)
                .ToListAsync();
        }

        public async Task<FavoriteCategory?> GetCategoryAsync(int categoryId, string userId)
        {
            return await context.FavoriteCategories
                .SingleOrDefaultAsync(fc => fc.FavoriteCategoryId == categoryId && fc.UserId == userId);
        }

        public async Task<FavoriteCategory> CreateCategoryAsync(FavoriteCategory category)
        {
            context.FavoriteCategories.Add(category);
            await context.SaveChangesAsync();
            return category;
        }

        public async Task<FavoriteCategory?> UpdateCategoryAsync(int categoryId, string name, string userId)
        {
            var category = await context.FavoriteCategories
                .SingleOrDefaultAsync(fc => fc.FavoriteCategoryId == categoryId && fc.UserId == userId);

            if (category == null) return null;

            category.Name = name;
            await context.SaveChangesAsync();
            return category;
        }

        public async Task<bool> DeleteCategoryAsync(int categoryId, string userId)
        {
            var category = await context.FavoriteCategories
                .Include(fc => fc.Favorites)
                .SingleOrDefaultAsync(fc => fc.FavoriteCategoryId == categoryId && fc.UserId == userId);

            if (category == null) return false;

            // Favorites will be deleted by Cascade Delete if configured, 
            // but we'll be explicit if needed. The model builder has Restrict for some relationships
            // though FavoriteCategory -> Favorite is usually cascade in logic.
            // In AppDbContext.cs line 364 it says .OnDelete(DeleteBehavior.Restrict);
            // So we MUST delete manually if Restrict is set.

            if (category.Favorites != null && category.Favorites.Count > 0)
            {
                context.Favorites.RemoveRange(category.Favorites);
            }

            context.FavoriteCategories.Remove(category);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<Favorite?> GetFavoriteAsync(int mangaId, int categoryId, string userId)
        {
            return await context.Favorites
                .SingleOrDefaultAsync(f => f.MangaId == mangaId && f.FavoriteCategoryId == categoryId && f.UserId == userId);
        }

        public async Task<Favorite> AddFavoriteAsync(Favorite favorite)
        {
            // Check if already exists to avoid duplicates
            var existing = await context.Favorites
                .SingleOrDefaultAsync(f => f.MangaId == favorite.MangaId &&
                                         f.FavoriteCategoryId == favorite.FavoriteCategoryId &&
                                         f.UserId == favorite.UserId);

            if (existing != null) return existing;

            favorite.DateAdded = DateTimeOffset.UtcNow;
            favorite.DateUpdated = DateTimeOffset.UtcNow;

            context.Favorites.Add(favorite);
            await context.SaveChangesAsync();
            return favorite;
        }

        public async Task<bool> RemoveFavoriteAsync(int mangaId, int categoryId, string userId)
        {
            var favorite = await context.Favorites
                .SingleOrDefaultAsync(f => f.MangaId == mangaId && f.FavoriteCategoryId == categoryId && f.UserId == userId);

            if (favorite == null) return false;

            context.Favorites.Remove(favorite);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<IEnumerable<Favorite>> GetFavoritesByCategoryAsync(int categoryId, string userId)
        {
            return await context.Favorites
                .AsNoTracking()
                .Include(f => f.Manga)
                .Where(f => f.FavoriteCategoryId == categoryId && f.UserId == userId)
                .OrderByDescending(f => f.DateAdded)
                .ToListAsync();
        }

        public async Task<IEnumerable<Favorite>> GetAllFavoritesAsync(string userId)
        {
            return await context.Favorites
                .AsNoTracking()
                .Include(f => f.Manga)
                .Include(f => f.FavoriteCategory)
                .Where(f => f.UserId == userId)
                .OrderByDescending(f => f.DateAdded)
                .ToListAsync();
        }

        public async Task<(List<Favorite> Items, int TotalCount)> GetAllFavoritesPagedAsync(string userId, int pageNumber, int pageSize)
        {
            var query = context.Favorites
                .AsNoTracking()
                .Include(f => f.Manga)
                .Include(f => f.FavoriteCategory)
                .Where(f => f.UserId == userId)
                .OrderByDescending(f => f.DateAdded);

            var totalCount = await query.CountAsync();
            var items = await query
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }
    }
}
