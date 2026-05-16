using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Mappers
{
    public static class FavoriteMapper
    {
        public static FavoriteCategoryDto ToDto(this FavoriteCategory category)
        {
            return new FavoriteCategoryDto
            {
                FavoriteCategoryId = category.FavoriteCategoryId,
                Name = category.Name
            };
        }

        public static FavoriteCategory ToEntity(this FavoriteCategoryDto dto, string userId)
        {
            return new FavoriteCategory
            {
                FavoriteCategoryId = dto.FavoriteCategoryId,
                Name = dto.Name,
                UserId = userId,
                Favorites = []
            };
        }

        public static FavoriteDto ToDto(this Favorite favorite)
        {
            return new FavoriteDto
            {
                MangaId = favorite.MangaId,
                FavoriteCategoryName = favorite.FavoriteCategory?.Name
            };
        }
    }
}
