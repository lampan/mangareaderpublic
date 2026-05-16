using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace MangaReaderV3Web.Htmx.Pages.Manga;

public class IndexModel(MangaApiClient mangaApi) : PageModel
{
    public sealed record CategoryOption(int Id, string Name);

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string SortBy { get; set; } = "lastModified";

    // Backward-compat only for older URLs carrying `descending`.
    [BindProperty(SupportsGet = true)]
    public bool Descending { get; set; } = true;

    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    [BindProperty(SupportsGet = true)]
    public int? CategoryId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? CatSort { get; set; }

    [BindProperty(SupportsGet = true)]
    public int PageSize { get; set; } = 24;

    [BindProperty(SupportsGet = true)]
    public int ThumbScale { get; set; } = 100;

    [BindProperty(SupportsGet = true)]
    public int GridGap { get; set; } = 16;

    [BindProperty(SupportsGet = true)]
    public int CardWidth { get; set; } = 180;

    public PagedResult<MangaDto> Result { get; set; } = new();
    public List<CategoryOption> Categories { get; set; } = [];
    public List<SearchSuggestionDto> Suggestions { get; set; } = [];
    public string SortParam => BuildSortParam(SortBy, Descending);

    public async Task<IActionResult> OnGetAsync()
    {
        NormalizeDisplaySettings();

        // Parse canonical sort values like "dateAdded_desc" into field + direction
        ParseSortValue();

        var request = new AdvancedSearchRequest
        {
            Query = Search,
            SortBy = SortBy,
            Descending = Descending,
            PageNumber = Math.Max(1, PageNumber),
            PageSize = PageSize,
            CategoryIds = CategoryId.HasValue ? [CategoryId.Value] : null
        };

        Result = await mangaApi.AdvancedSearchAsync(request);
        Categories = await LoadCategoryOptionsAsync();

        // HTMX request: return controls + count + grid so stateful controls stay in sync.
        if (Request.Headers.ContainsKey("HX-Request"))
        {
            var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), ModelState)
            {
                Model = this
            };

            return new PartialViewResult
            {
                ViewName = "Manga/_ListContentPartial",
                ViewData = viewData
            };
        }

        return Page();
    }

    public async Task<IActionResult> OnGetSuggestionsAsync(string? query, string? search = null)
    {
        var raw = (query ?? search)?.Trim() ?? string.Empty;
        var suggestionQuery = ExtractSuggestionQuery(raw);
        if (suggestionQuery.Length < 2)
        {
            Suggestions = [];
        }
        else
        {
            Suggestions = await mangaApi.GetSearchSuggestionsAsync(suggestionQuery, limitPerType: 5);
        }

        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), ModelState)
        {
            Model = Suggestions
        };

        return new PartialViewResult
        {
            ViewName = "Manga/_SearchSuggestionsPartial",
            ViewData = viewData
        };
    }

    public async Task<IActionResult> OnGetHoverCardAsync(int id)
    {
        var manga = await mangaApi.GetMangaByIdAsync(id);
        if (manga is null)
            return Content(string.Empty);

        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), ModelState)
        {
            Model = manga
        };

        return new PartialViewResult
        {
            ViewName = "Manga/_HoverPopoverPartial",
            ViewData = viewData
        };
    }

    private static string ExtractSuggestionQuery(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return string.Empty;

        var lastPart = parts[^1];
        var colonIndex = lastPart.LastIndexOf(':');
        if (colonIndex > 0 && colonIndex < lastPart.Length - 1)
            return lastPart[(colonIndex + 1)..];

        return lastPart;
    }

    private void NormalizeDisplaySettings()
    {
        // Keep paging values predictable for query string and API calls.
        PageSize = PageSize switch
        {
            <= 12 => 12,
            <= 24 => 24,
            <= 48 => 48,
            _ => 96
        };

        ThumbScale = Math.Clamp(ThumbScale, 70, 140);
        GridGap = Math.Clamp(GridGap, 8, 32);
        CardWidth = Math.Clamp(CardWidth, 120, 400);
    }

    private void ParseSortValue()
    {
        // Canonical format is sortBy=<field>_<asc|desc>.
        // Keep backward compatibility for old URLs that still pass plain field + descending flag.
        if (SortBy.EndsWith("_asc", StringComparison.Ordinal))
        {
            SortBy = SortBy[..^4];
            Descending = false;
        }
        else if (SortBy.EndsWith("_desc", StringComparison.Ordinal))
        {
            SortBy = SortBy[..^5];
            Descending = true;
        }
        // Values without suffix keep Descending from query/default for compatibility.
    }

    private static string BuildSortParam(string sortBy, bool descending) =>
        $"{sortBy}_{(descending ? "desc" : "asc")}";

    public static string ToSortParam(string sortBy, bool descending) =>
        BuildSortParam(sortBy, descending);

    public static (string sortBy, bool descending) FromSortParam(string sortParam, bool defaultDescending = true)
    {
        if (sortParam.EndsWith("_asc", StringComparison.Ordinal))
            return (sortParam[..^4], false);

        if (sortParam.EndsWith("_desc", StringComparison.Ordinal))
            return (sortParam[..^5], true);

        return (sortParam, defaultDescending);
    }

    private async Task<List<CategoryOption>> LoadCategoryOptionsAsync()
    {
        try
        {
            var categories = await mangaApi.GetCategoriesAsync();
            var flat = new List<CategoryOption>();
            var sortKey = string.IsNullOrWhiteSpace(CatSort) ? "modified_desc" : CatSort;
            FlattenCategories(categories, flat, 0, sortKey);
            return flat;
        }
        catch
        {
            return [];
        }
    }

    private static void FlattenCategories(IEnumerable<CategoryDto> categories, List<CategoryOption> target, int depth, string catSort)
    {
        var ordered = catSort switch
        {
            "name_desc" => categories.OrderByDescending(c => c.CategoryName, StringComparer.OrdinalIgnoreCase),
            "modified_desc" => categories
                .OrderByDescending(c => c.LastModified)
                .ThenBy(c => c.CategoryName, StringComparer.OrdinalIgnoreCase),
            "created_desc" => categories
                .OrderByDescending(c => c.CreatedAt)
                .ThenBy(c => c.CategoryName, StringComparer.OrdinalIgnoreCase),
            _ => categories.OrderBy(c => c.CategoryName, StringComparer.OrdinalIgnoreCase)
        };

        foreach (var category in ordered)
        {
            var indent = depth > 0 ? new string('\u00A0', depth * 3) + "\u21B3 " : string.Empty;
            target.Add(new CategoryOption(category.CategoryId, $"{indent}{category.CategoryName}"));
            if (category.SubCategories.Count > 0)
            {
                FlattenCategories(category.SubCategories, target, depth + 1, catSort);
            }
        }
    }
}
