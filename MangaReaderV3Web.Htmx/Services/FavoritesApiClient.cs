using System.Net.Http.Headers;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Htmx.Models;
using FavoriteCategoryDto = MangaReaderV3Web.Htmx.Models.FavoriteCategoryDto;

namespace MangaReaderV3Web.Htmx.Services;

public class FavoritesApiClient(
    IFavoritesClient favoritesClient,
    IHttpContextAccessor httpContextAccessor)
{
    public async Task<List<FavoriteCategoryDto>> GetCategoriesAsync()
    {
        ApplyAuth();
        try
        {
            var cats = await favoritesClient.GetCategoriesAsync();
            return cats.Select(c => new FavoriteCategoryDto
            {
                FavoriteCategoryId = c.FavoriteCategoryId,
                Name = c.Name ?? string.Empty
            }).ToList();
        }
        catch (ApiException ex) when (ex.StatusCode is 401 or 403)
        {
            return [];
        }
    }

    /// <summary>Returns the set of category names this manga belongs to.</summary>
    public async Task<HashSet<string>> GetCategoryNamesForMangaAsync(int mangaId)
    {
        ApplyAuth();
        try
        {
            // GetMyFavorites returns flat (MangaId, CategoryName) pairs — load a large page
            var all = await favoritesClient.GetMyFavoritesAsync(1, 1000);
            return all.Items?
                .Where(f => f.MangaId == mangaId)
                .Select(f => f.FavoriteCategoryName ?? string.Empty)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
                ?? [];
        }
        catch (ApiException ex) when (ex.StatusCode is 401 or 403)
        {
            return [];
        }
    }

    public async Task<bool> IsFavoritedAsync(int mangaId) =>
        (await GetCategoryNamesForMangaAsync(mangaId)).Count > 0;

    public async Task<List<MangaDto>> GetMangaInCategoryAsync(int categoryId)
    {
        ApplyAuth();
        try
        {
            var manga = await favoritesClient.GetFavoritesByCategoryAsync(categoryId);
            return manga.Select(m => new MangaDto
            {
                MangaId = m.MangaId,
                Title = m.Title ?? string.Empty,
                ThumbnailPath = m.ThumbnailPath,
                TotalPages = m.TotalPages ?? 0,
                Rating = m.Rating,
                MangaTags = [],
                MangaAuthors = [],
                MangaArtists = [],
                MangaSeries = [],
                Parodies = [],
                Characters = [],
                MangaEvents = [],
                MangaGroups = []
            }).ToList();
        }
        catch (ApiException ex) when (ex.StatusCode is 401 or 403 or 404)
        {
            return [];
        }
    }

    public async Task AddAsync(int mangaId, string categoryName)
    {
        ApplyAuth();
        try
        {
            await favoritesClient.AddFavoriteAsync(new FavoriteDto
            {
                MangaId = mangaId,
                FavoriteCategoryName = categoryName
            });
        }
        catch (ApiException) { }
    }

    public async Task RemoveAsync(int mangaId, string categoryName)
    {
        ApplyAuth();
        try
        {
            await favoritesClient.RemoveFavoriteAsync(mangaId, categoryName);
        }
        catch (ApiException) { }
    }

    public async Task<FavoriteCategoryDto?> CreateCategoryAsync(string name)
    {
        ApplyAuth();
        try
        {
            var cat = await favoritesClient.CreateCategoryAsync(name);
            return new FavoriteCategoryDto
            {
                FavoriteCategoryId = cat.FavoriteCategoryId,
                Name = cat.Name ?? string.Empty
            };
        }
        catch (ApiException)
        {
            return null;
        }
    }

    public async Task DeleteCategoryAsync(int id)
    {
        ApplyAuth();
        try { await favoritesClient.DeleteCategoryAsync(id); }
        catch (ApiException) { }
    }

    private void ApplyAuth()
    {
        if (favoritesClient.HttpClient is null) return;
        var token = httpContextAccessor.HttpContext?.Session.GetString("JwtToken");
        favoritesClient.HttpClient.DefaultRequestHeaders.Authorization =
            string.IsNullOrWhiteSpace(token)
                ? null
                : new AuthenticationHeaderValue("Bearer", token);
    }
}
