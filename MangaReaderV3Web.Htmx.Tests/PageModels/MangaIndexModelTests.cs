using MangaReaderV3Web.Htmx.Pages.Manga;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Tests.PageModels;

public class MangaIndexModelTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private IndexModel CreateModel()
    {
        var apiClient = PageModelTestHelper.CreateMangaApiClient(_handler);
        return new IndexModel(apiClient);
    }

    // --- Sort parsing ---

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_DateAddedAsc()
    {
        var model = CreateModel();
        model.SortBy = "dateAdded_asc";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("dateAdded", model.SortBy);
        Assert.False(model.Descending);
    }

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_TitleDesc()
    {
        var model = CreateModel();
        model.SortBy = "title_desc";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("title", model.SortBy);
        Assert.True(model.Descending);
    }

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_TitleAsc()
    {
        var model = CreateModel();
        model.SortBy = "title_asc";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("title", model.SortBy);
        Assert.False(model.Descending);
    }

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_RatingAsc()
    {
        var model = CreateModel();
        model.SortBy = "rating_asc";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("rating", model.SortBy);
        Assert.False(model.Descending);
    }

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_RatingNoSuffix_KeepsDescendingDefault()
    {
        var model = CreateModel();
        model.SortBy = "rating";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("rating", model.SortBy);
        Assert.True(model.Descending); // default is true
    }

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_LastViewedNoSuffix()
    {
        var model = CreateModel();
        model.SortBy = "lastViewed";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("lastViewed", model.SortBy);
        Assert.True(model.Descending);
    }

    [Fact]
    public async Task OnGetAsync_ParsesSortValue_LastModifiedAsc()
    {
        var model = CreateModel();
        model.SortBy = "lastModified_asc";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("lastModified", model.SortBy);
        Assert.False(model.Descending);
    }

    [Fact]
    public async Task OnGetAsync_DefaultSort_LastModifiedDescending()
    {
        var model = CreateModel();
        // Don't set SortBy — uses default
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("lastModified", model.SortBy);
        Assert.True(model.Descending);
    }

    // --- Page number clamping ---

    [Fact]
    public async Task OnGetAsync_ClampsPageToMinimum1_WhenZero()
    {
        var model = CreateModel();
        model.PageNumber = 0;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        // The request should have PageNumber = 1 (not 0)
        Assert.Equal(1, _handler.LastSearchRequest!.PageNumber);
    }

    [Fact]
    public async Task OnGetAsync_ClampsPageToMinimum1_WhenNegative()
    {
        var model = CreateModel();
        model.PageNumber = -5;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(1, _handler.LastSearchRequest!.PageNumber);
    }

    [Fact]
    public async Task OnGetAsync_PassesValidPageNumber()
    {
        var model = CreateModel();
        model.PageNumber = 3;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(3, _handler.LastSearchRequest!.PageNumber);
    }

    // --- Search ---

    [Fact]
    public async Task OnGetAsync_PassesSearchTermToApi()
    {
        var model = CreateModel();
        model.Search = "dragon ball";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("dragon ball", _handler.LastSearchRequest!.Query);
        Assert.Null(_handler.LastSearchRequest!.Term);
    }

    [Fact]
    public async Task OnGetAsync_PassesNullSearchWhenEmpty()
    {
        var model = CreateModel();
        model.Search = null;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Null(_handler.LastSearchRequest!.Query);
        Assert.Null(_handler.LastSearchRequest!.Term);
    }

    [Fact]
    public async Task OnGetAsync_PassesAdvancedSyntaxInQueryField()
    {
        var model = CreateModel();
        model.Search = "artist:test -tag:yaoi";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal("artist:test -tag:yaoi", _handler.LastSearchRequest!.Query);
        Assert.Null(_handler.LastSearchRequest!.Term);
    }

    // --- Category ---

    [Fact]
    public async Task OnGetAsync_PassesCategoryIdToApi()
    {
        var model = CreateModel();
        model.CategoryId = 5;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal([5], _handler.LastSearchRequest!.CategoryIds);
    }

    [Fact]
    public async Task OnGetAsync_PassesNullCategoryIdsWhenNoCategorySelected()
    {
        var model = CreateModel();
        model.CategoryId = null;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Null(_handler.LastSearchRequest!.CategoryIds);
    }

    // --- Category flattening ---

    [Fact]
    public async Task OnGetAsync_FlattensCategoriesWithIndentation()
    {
        _handler.CategoriesResult = TestData.CreateCategories();
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        // Categories should be flattened and alphabetically ordered
        Assert.True(model.Categories.Count > 0);

        // Top-level: Action, Romance (alphabetical)
        var topNames = model.Categories
            .Where(c => !c.Name.Contains('\u21B3'))
            .Select(c => c.Name)
            .ToList();
        Assert.Contains("Action", topNames);
        Assert.Contains("Romance", topNames);

        // Sub-categories should be indented with arrow character
        var subNames = model.Categories
            .Where(c => c.Name.Contains('\u21B3'))
            .ToList();
        Assert.True(subNames.Count > 0);
    }

    [Fact]
    public async Task OnGetAsync_HandlesEmptyCategories()
    {
        _handler.CategoriesResult = [];
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Empty(model.Categories);
    }

    [Fact]
    public async Task OnGetAsync_CatSortNameDesc_OrdersTopLevelCategoriesDescending()
    {
        _handler.CategoriesResult = TestData.CreateCategories();
        var model = CreateModel();
        model.CatSort = "name_desc";
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        var topNames = model.Categories
            .Where(c => !c.Name.Contains('\u21B3'))
            .Select(c => c.Name)
            .ToList();

        Assert.Equal(["Romance", "Action"], topNames);
    }

    // --- PageSize ---

    [Fact]
    public async Task OnGetAsync_UsesDefaultPageSize24()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(24, _handler.LastSearchRequest!.PageSize);
    }

    [Fact]
    public async Task OnGetAsync_UsesProvidedPageSize48()
    {
        var model = CreateModel();
        model.PageSize = 48;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(48, _handler.LastSearchRequest!.PageSize);
    }

    [Fact]
    public async Task OnGetAsync_NormalizesPageSizeToAllowedBuckets()
    {
        var model = CreateModel();
        model.PageSize = 30;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(48, _handler.LastSearchRequest!.PageSize);
        Assert.Equal(48, model.PageSize);
    }

    [Fact]
    public async Task OnGetAsync_ClampsThumbScale_GridGap_AndCardWidth()
    {
        var model = CreateModel();
        model.ThumbScale = 500;
        model.GridGap = 1;
        model.CardWidth = 999;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(140, model.ThumbScale);
        Assert.Equal(8, model.GridGap);
        Assert.Equal(400, model.CardWidth);
    }

    // --- HTMX partial vs full page ---

    [Fact]
    public async Task OnGetAsync_ReturnsPartialForHtmxRequest()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model, isHtmxRequest: true);

        var result = await model.OnGetAsync();

        Assert.IsType<PartialViewResult>(result);
    }

    [Fact]
    public async Task OnGetAsync_ReturnsPartialWithCorrectName()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model, isHtmxRequest: true);

        var result = await model.OnGetAsync();

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_ListContentPartial", partial.ViewName);
    }

    [Fact]
    public async Task OnGetAsync_ReturnsFullPageForNormalRequest()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model, isHtmxRequest: false);

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
    }

    // --- Result is set ---

    [Fact]
    public async Task OnGetAsync_SetsResultFromApi()
    {
        _handler.SearchResult = TestData.CreatePagedResult(itemCount: 3, totalCount: 100, pageNumber: 2);
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(3, model.Result.Items.Count);
        Assert.Equal(100, model.Result.TotalCount);
        Assert.Equal(2, model.Result.PageNumber);
    }

    [Fact]
    public async Task OnGetSuggestionsAsync_ReturnsPartial()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetSuggestionsAsync("artist");

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_SearchSuggestionsPartial", partial.ViewName);
        Assert.NotNull(partial.ViewData?.Model);
    }

    [Fact]
    public async Task OnGetSuggestionsAsync_ShortQueryReturnsEmptyList()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetSuggestionsAsync("a");

        var partial = Assert.IsType<PartialViewResult>(result);
        var suggestions = Assert.IsType<List<MangaReaderV3Web.Htmx.Models.SearchSuggestionDto>>(partial.ViewData!.Model);
        Assert.Empty(suggestions);
    }

    [Fact]
    public async Task OnGetSuggestionsAsync_UsesSearchFallbackWhenQueryMissing()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetSuggestionsAsync(query: null, search: "artist");

        var partial = Assert.IsType<PartialViewResult>(result);
        var suggestions = Assert.IsType<List<MangaReaderV3Web.Htmx.Models.SearchSuggestionDto>>(partial.ViewData!.Model);
        Assert.NotEmpty(suggestions);
        Assert.Contains(suggestions, s => s.SearchTerm.Contains("artist", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task OnGetHoverCardAsync_ReturnsPartialWhenMangaExists()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetHoverCardAsync(1);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_HoverPopoverPartial", partial.ViewName);
        var manga = Assert.IsType<MangaReaderV3Web.Htmx.Models.MangaDto>(partial.ViewData!.Model);
        Assert.Equal(1, manga.MangaId);
    }

    [Fact]
    public async Task OnGetHoverCardAsync_ReturnsEmptyForMissingManga()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetHoverCardAsync(999);

        var content = Assert.IsType<ContentResult>(result);
        Assert.Equal(string.Empty, content.Content);
    }

    // --- Combined sort + direction to API ---

    [Theory]
    [InlineData("dateAdded", "dateAdded", true)]
    [InlineData("dateAdded_asc", "dateAdded", false)]
    [InlineData("title_asc", "title", false)]
    [InlineData("title_desc", "title", true)]
    [InlineData("rating", "rating", true)]
    [InlineData("rating_asc", "rating", false)]
    [InlineData("lastViewed", "lastViewed", true)]
    [InlineData("viewCount", "viewCount", true)]
    [InlineData("lastModified", "lastModified", true)]
    [InlineData("lastModified_asc", "lastModified", false)]
    public async Task OnGetAsync_CombinedSortValues_ParsedCorrectly(
        string inputSort, string expectedSortBy, bool expectedDescending)
    {
        var model = CreateModel();
        model.SortBy = inputSort;
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.Equal(expectedSortBy, _handler.LastSearchRequest!.SortBy);
        Assert.Equal(expectedDescending, _handler.LastSearchRequest.Descending);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
