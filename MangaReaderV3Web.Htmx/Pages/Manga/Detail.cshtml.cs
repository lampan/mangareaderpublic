using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Pages.Manga;

public class DetailModel(MangaApiClient mangaApi, FavoritesApiClient favApi) : PageModel
{
    public MangaDto? Manga { get; set; }
    public bool IsFavorited { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        Manga = await mangaApi.GetMangaByIdAsync(id);

        if (Manga is not null && HttpContext.Session.GetString("JwtToken") is not null)
            IsFavorited = await favApi.IsFavoritedAsync(id);

        return Page();
    }
}
