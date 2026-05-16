using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Services;

namespace MangaReaderV3Web.Htmx.Pages;

[IgnoreAntiforgeryToken]
public class FavoritesModel(FavoritesApiClient favApi) : PageModel
{
    public List<FavoriteCategoryDto> Categories { get; set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        // Defense-in-depth: when the global auth gate is disabled (e.g. in tests),
        // the page still requires a JWT in session to render meaningfully.
        if (!IsLoggedIn()) return RedirectToPage("/Login");
        Categories = await favApi.GetCategoriesAsync();
        return Page();
    }

    // ── Modal content ──────────────────────────────────────────────────────────

    public async Task<IActionResult> OnGetModalAsync(int mangaId)
    {
        if (!IsLoggedIn()) return Unauthorized();
        var categories = await favApi.GetCategoriesAsync();
        var inCategories = await favApi.GetCategoryNamesForMangaAsync(mangaId);
        return ModalPartial(mangaId, categories, inCategories);
    }

    public async Task<IActionResult> OnPostToggleAsync(int mangaId, string categoryName, bool add)
    {
        if (!IsLoggedIn()) return Unauthorized();
        if (add)
            await favApi.AddAsync(mangaId, categoryName);
        else
            await favApi.RemoveAsync(mangaId, categoryName);

        var categories = await favApi.GetCategoriesAsync();
        var inCategories = await favApi.GetCategoryNamesForMangaAsync(mangaId);
        return ModalPartial(mangaId, categories, inCategories);
    }

    public async Task<IActionResult> OnPostCreateModalCategoryAsync(int mangaId, string newCategoryName)
    {
        if (!IsLoggedIn()) return Unauthorized();
        var trimmed = newCategoryName?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(trimmed))
        {
            await favApi.CreateCategoryAsync(trimmed);
            await favApi.AddAsync(mangaId, trimmed);
        }
        var categories = await favApi.GetCategoriesAsync();
        var inCategories = await favApi.GetCategoryNamesForMangaAsync(mangaId);
        return ModalPartial(mangaId, categories, inCategories);
    }

    // ── Favorites page actions ─────────────────────────────────────────────────

    public async Task<IActionResult> OnPostCreatePageCategoryAsync(string name)
    {
        if (!IsLoggedIn()) return Unauthorized();
        var trimmed = name?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(trimmed))
            await favApi.CreateCategoryAsync(trimmed);
        Response.Headers["HX-Refresh"] = "true";
        return new OkResult();
    }

    public async Task<IActionResult> OnPostDeleteCategoryAsync(int categoryId)
    {
        if (!IsLoggedIn()) return Unauthorized();
        await favApi.DeleteCategoryAsync(categoryId);
        // HTMX will delete the target element (hx-swap="outerHTML" + empty response)
        return Content(string.Empty, "text/html");
    }

    public async Task<IActionResult> OnGetCategoryMangaAsync(int categoryId, string categoryName)
    {
        if (!IsLoggedIn()) return Unauthorized();
        var manga = await favApi.GetMangaInCategoryAsync(categoryId);
        return MangaPartial(manga, categoryId, categoryName);
    }

    public async Task<IActionResult> OnPostRemoveMangaAsync(int mangaId, string categoryName, int categoryId)
    {
        if (!IsLoggedIn()) return Unauthorized();
        await favApi.RemoveAsync(mangaId, categoryName);
        var manga = await favApi.GetMangaInCategoryAsync(categoryId);
        return MangaPartial(manga, categoryId, categoryName);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private bool IsLoggedIn() => HttpContext.Session.GetString("JwtToken") is not null;

    private PartialViewResult ModalPartial(
        int mangaId,
        List<FavoriteCategoryDto> categories,
        HashSet<string> inCategories)
    {
        var vd = new ViewDataDictionary(new EmptyModelMetadataProvider(), ModelState);
        vd["MangaId"] = mangaId;
        vd["Categories"] = categories;
        vd["InCategories"] = inCategories;
        return new PartialViewResult { ViewName = "Manga/_FavModalPartial", ViewData = vd };
    }

    private PartialViewResult MangaPartial(
        List<MangaDto> manga,
        int categoryId,
        string categoryName)
    {
        var vd = new ViewDataDictionary(new EmptyModelMetadataProvider(), ModelState);
        vd["Manga"] = manga;
        vd["CategoryId"] = categoryId;
        vd["CategoryName"] = categoryName;
        return new PartialViewResult { ViewName = "Manga/_FavCategoryMangaPartial", ViewData = vd };
    }
}
