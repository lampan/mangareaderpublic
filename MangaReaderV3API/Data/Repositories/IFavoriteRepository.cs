using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Data.Repositories
{
    public interface IFavoriteRepository
    {
        Task<IEnumerable<FavoriteCategory>> GetCategoriesAsync(string userId);
        Task<FavoriteCategory?> GetCategoryAsync(int categoryId, string userId);
        Task<FavoriteCategory> CreateCategoryAsync(FavoriteCategory category);
        Task<FavoriteCategory?> UpdateCategoryAsync(int categoryId, string name, string userId);
        Task<bool> DeleteCategoryAsync(int categoryId, string userId);
        Task<Favorite?> GetFavoriteAsync(int mangaId, int categoryId, string userId);
        Task<Favorite> AddFavoriteAsync(Favorite favorite);
        Task<bool> RemoveFavoriteAsync(int mangaId, int categoryId, string userId);
        Task<IEnumerable<Favorite>> GetFavoritesByCategoryAsync(int categoryId, string userId);
        Task<IEnumerable<Favorite>> GetAllFavoritesAsync(string userId);
        Task<(List<Favorite> Items, int TotalCount)> GetAllFavoritesPagedAsync(string userId, int pageNumber, int pageSize);
    }
}
