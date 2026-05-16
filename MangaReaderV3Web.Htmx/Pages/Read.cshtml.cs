using MangaReaderV3Web.Htmx.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Text.Json;

namespace MangaReaderV3Web.Htmx.Pages;

public class ReadModel(MangaApiClient mangaApi, FavoritesApiClient favApi) : PageModel
{
    public sealed record ChapterNavLink(int MangaId, string MangaTitle, int ChapterNumber, string? ChapterTitle);

    public int Id { get; set; }
    public int CurrentPage { get; set; }
    public int TotalPages { get; set; }
    public string Title { get; set; } = "Manga Reader";
    public string CurrentPageImageUrl { get; private set; } = string.Empty;
    public string PageImageUrlPrefix { get; private set; } = string.Empty;
    public ChapterNavLink? PrevChapter { get; private set; }
    public ChapterNavLink? NextChapter { get; private set; }
    public bool IsFavorited { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, int pageNum)
    {
        Id = id;
        CurrentPage = Math.Max(1, pageNum);

        var mangaTask = mangaApi.GetMangaByIdAsync(id);
        var viewTask = mangaApi.IncrementViewCountAsync(id);
        await Task.WhenAll(mangaTask, viewTask);

        var manga = mangaTask.Result;
        if (manga is null)
            return RedirectToPage("/Manga/Index");

        TotalPages = manga.TotalPages;
        Title = manga.Title;
        CurrentPage = Math.Min(CurrentPage, TotalPages);
        CurrentPageImageUrl = $"/api/Manga/{id}/page/{CurrentPage}";
        PageImageUrlPrefix = $"/api/Manga/{id}/page/";

        var chaptersTask = LoadChapterNavigationAsync(id);
        var favTask = HttpContext.Session.GetString("JwtToken") is not null
            ? favApi.IsFavoritedAsync(id)
            : Task.FromResult(false);
        await Task.WhenAll(chaptersTask, favTask);
        IsFavorited = favTask.Result;

        return Page();
    }

    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> OnPostSyncProgressAsync(int id, int pageNum)
    {
        return await SyncProgressAsync(id, pageNum);
    }

    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> OnPutSyncProgressAsync(int id, int pageNum)
    {
        return await SyncProgressAsync(id, pageNum);
    }

    private async Task<IActionResult> SyncProgressAsync(int id, int pageNum)
    {
        _ = pageNum; // Route consistency only; payload carries current page.

        if (string.IsNullOrWhiteSpace(HttpContext.Session.GetString("JwtToken")))
            return Unauthorized();

        Models.UpdateReadingProgressRequestDto? body;
        try
        {
            body = await Request.ReadFromJsonAsync<Models.UpdateReadingProgressRequestDto>();
        }
        catch (InvalidOperationException)
        {
            return BadRequest();
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        if (body is null)
            return BadRequest();

        var currentPage = Math.Max(1, body.CurrentPage);
        var updated = await mangaApi.UpdateReadingProgressAsync(id, currentPage, body.SessionDurationSeconds);
        if (!updated)
            return Unauthorized();

        return new OkResult();
    }

    private async Task LoadChapterNavigationAsync(int mangaId)
    {
        var group = await mangaApi.GetChapterGroupForMangaAsync(mangaId);
        if (group?.Chapters is null || group.Chapters.Count == 0)
            return;

        var ordered = group.Chapters.OrderBy(c => c.ChapterNumber).ToList();
        var currentIndex = ordered.FindIndex(c => c.MangaId == mangaId);
        if (currentIndex < 0)
            return;

        if (currentIndex > 0)
            PrevChapter = ToNavLink(ordered[currentIndex - 1]);

        if (currentIndex < ordered.Count - 1)
            NextChapter = ToNavLink(ordered[currentIndex + 1]);
    }

    private static ChapterNavLink ToNavLink(Models.MangaChapterLinkDto chapter) =>
        new(chapter.MangaId, chapter.MangaTitle, chapter.ChapterNumber, chapter.ChapterTitle);
}
