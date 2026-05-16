using System.Security.Claims;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class FavoritesController(IFavoriteRepository repository) : ControllerBase
    {
        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("User ID not found in claims.");

        [HttpGet("categories")]
        public async Task<ActionResult<IEnumerable<FavoriteCategoryDto>>> GetCategories()
        {
            var categories = await repository.GetCategoriesAsync(UserId);
            return Ok(categories.Select(c => c.ToDto()));
        }

        [HttpPost("categories")]
        public async Task<ActionResult<FavoriteCategoryDto>> CreateCategory([FromQuery] string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return this.ApiBadRequest("Name is required.");
            if (name.Length > 200) return this.ApiBadRequest("Name cannot exceed 200 characters.");

            var category = new FavoriteCategory
            {
                Name = name,
                UserId = UserId,
                Favorites = []
            };

            var created = await repository.CreateCategoryAsync(category);
            return Ok(created.ToDto());
        }

        [HttpDelete("categories/{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var success = await repository.DeleteCategoryAsync(id, UserId);
            if (!success) return NotFound();
            return NoContent();
        }

        [HttpPut("categories/{id}")]
        public async Task<ActionResult<FavoriteCategoryDto>> UpdateCategory(int id, [FromQuery] string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return this.ApiBadRequest("Name is required.");
            if (name.Length > 200) return this.ApiBadRequest("Name cannot exceed 200 characters.");

            var updated = await repository.UpdateCategoryAsync(id, name, UserId);
            if (updated == null) return NotFound();

            return Ok(updated.ToDto());
        }

        [HttpGet("categories/{id}/manga")]
        public async Task<ActionResult<IEnumerable<MangaDTO>>> GetFavoritesByCategory(int id)
        {
            var favorites = await repository.GetFavoritesByCategoryAsync(id, UserId);
            // Assuming MangaMapper exists and has ToDto
            return Ok(favorites.Select(f => f.Manga!.ToDto()));
        }

        [HttpGet("my")]
        public async Task<ActionResult<PagedResult<FavoriteDto>>> GetMyFavorites(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 50)
        {
            pageNumber = Math.Max(1, pageNumber);
            pageSize = Math.Clamp(pageSize, 1, 200);

            var (items, totalCount) = await repository.GetAllFavoritesPagedAsync(UserId, pageNumber, pageSize);
            return Ok(new PagedResult<FavoriteDto>
            {
                Items = items.Select(f => f.ToDto()).ToList(),
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
            });
        }

        [HttpPost("add")]
        public async Task<ActionResult<FavoriteDto>> AddFavorite([FromBody] FavoriteDto dto)
        {
            var category = (await repository.GetCategoriesAsync(UserId))
                .FirstOrDefault(c => c.Name == dto.FavoriteCategoryName);

            if (category == null) return BadRequest("Category not found.");

            var favorite = new Favorite
            {
                MangaId = dto.MangaId,
                FavoriteCategoryId = category.FavoriteCategoryId,
                UserId = UserId
            };

            var created = await repository.AddFavoriteAsync(favorite);
            return Ok(created.ToDto());
        }

        [HttpDelete("remove")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> RemoveFavorite(int mangaId, string categoryName)
        {
            var category = (await repository.GetCategoriesAsync(UserId))
                .FirstOrDefault(c => c.Name == categoryName);

            if (category == null) return this.ApiNotFound("Category not found.");

            var success = await repository.RemoveFavoriteAsync(mangaId, category.FavoriteCategoryId, UserId);
            if (!success) return this.ApiNotFound("Favorite not found in this category.");
            return NoContent();
        }
    }
}
