using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Pages;

public class ProgressModel(MangaApiClient mangaApi) : PageModel
{
    public List<ReadingProgressDto> Items { get; private set; } = [];
    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(HttpContext.Session.GetString("JwtToken"));

    public async Task OnGetAsync()
    {
        if (!IsAuthenticated)
            return;

        var progress = await mangaApi.GetAllReadingProgressAsync(page: 1, pageSize: 100);
        Items = progress
            .OrderByDescending(p => p.LastReadAt ?? p.StartedAt ?? DateTimeOffset.MinValue)
            .ToList();
    }
}
