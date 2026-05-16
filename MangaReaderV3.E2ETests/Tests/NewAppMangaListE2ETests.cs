using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

[TestFixture]
[Category("E2E")]
public class NewAppMangaListE2ETests : PlaywrightFixture
{
    protected override Task PerformAutoLoginAsync() => LoginAsAdminNewAppAsync();

    private string _uniqueId = string.Empty;
    private string _inTitle = string.Empty;
    private string _outTitle = string.Empty;
    private string _inMangaId = string.Empty;
    private string _outMangaId = string.Empty;
    private int _categoryId;
    private string _categoryName = string.Empty;

    private ILocator CardByTitle(string title) =>
        Page.Locator(".manga-card").Filter(new() { HasText = title }).First;

    private ILocator CardById(string mangaId) =>
        Page.GetByTestId($"manga-card-{mangaId}");

    private async Task WaitForListSettledAsync()
    {
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Page.WaitForTimeoutAsync(500);
    }

    private async Task SeedMangaBatchAsync(string prefix, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var resp = await ApiRequest!.PostAsync("/api/Manga", new()
            {
                DataObject = new
                {
                    title = $"{prefix}_{_uniqueId}_{i:D3}",
                    description = "Blazor Web pagination seed",
                    path = $"/app/newapp/seed/{prefix}/{_uniqueId}/{i:D3}",
                    dateAdded = DateTimeOffset.UtcNow.AddMinutes(-i),
                    dateUpdated = DateTimeOffset.UtcNow.AddMinutes(-i),
                    totalPages = 2
                }
            });
            Assert.That(resp.Ok, Is.True, $"Failed to create seeded manga #{i}. Status: {resp.Status}");
        }
    }

    [SetUp]
    public new async Task SetupAsync()
    {
        _uniqueId = Guid.NewGuid().ToString("N")[..8];
        _inTitle = $"newappin-{_uniqueId}";
        _outTitle = $"newappout-{_uniqueId}";
        _categoryName = $"newappcat-{_uniqueId}";

        var ensureCategoryResp = await ApiRequest!.PostAsync("/api/manga/categories/ensure", new()
        {
            DataObject = new List<string> { _categoryName }
        });
        Assert.That(ensureCategoryResp.Ok, Is.True, $"Failed to ensure category. Status: {ensureCategoryResp.Status}");
        var ensureJson = await ensureCategoryResp.JsonAsync();
        Assert.That(ensureJson.HasValue, Is.True, "Ensure category response was empty.");
        Assert.That(ensureJson.Value.TryGetProperty("categoryId", out var categoryIdProp), Is.True, "Ensure category response missing categoryId.");
        _categoryId = categoryIdProp.GetInt32();

        var inResp = await ApiRequest.PostAsync("/api/Manga", new()
        {
            DataObject = new
            {
                title = _inTitle,
                description = "Blazor Web list test in-result",
                path = $"/app/newapp/{_uniqueId}/in",
                dateAdded = DateTimeOffset.UtcNow,
                dateUpdated = DateTimeOffset.UtcNow,
                totalPages = 3,
                categoryId = _categoryId
            }
        });
        Assert.That(inResp.Ok, Is.True, $"Failed to create in-result manga. Status: {inResp.Status}");
        var inJson = await inResp.JsonAsync();
        Assert.That(inJson.HasValue, Is.True, "In-result manga response was empty.");
        Assert.That(inJson.Value.TryGetProperty("mangaId", out var inId), Is.True, "In-result manga missing mangaId.");
        _inMangaId = inId.ToString();

        var outResp = await ApiRequest.PostAsync("/api/Manga", new()
        {
            DataObject = new
            {
                title = _outTitle,
                description = "Blazor Web list test out-result",
                path = $"/app/newapp/{_uniqueId}/out",
                dateAdded = DateTimeOffset.UtcNow,
                dateUpdated = DateTimeOffset.UtcNow,
                totalPages = 3
            }
        });
        Assert.That(outResp.Ok, Is.True, $"Failed to create out-result manga. Status: {outResp.Status}");
        var outJson = await outResp.JsonAsync();
        Assert.That(outJson.HasValue, Is.True, "Out-result manga response was empty.");
        Assert.That(outJson.Value.TryGetProperty("mangaId", out var outId), Is.True, "Out-result manga missing mangaId.");
        _outMangaId = outId.ToString();
    }

    [Test]
    public async Task NewApp_MangaList_QuerySearch_ShouldShowMatchingCardOnly()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga?q={Uri.EscapeDataString($"\"{_inTitle}\"")}");
        await WaitForListSettledAsync();
        await Expect(CardById(_inMangaId)).ToBeVisibleAsync(new() { Timeout = 10000 });
        await Expect(CardById(_outMangaId)).ToHaveCountAsync(0);
    }

    [Test]
    public async Task NewApp_MangaList_DetailsButton_ShouldOpenNewDetailRoute()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga?q={Uri.EscapeDataString($"\"{_inTitle}\"")}");
        await WaitForListSettledAsync();

        var inCard = CardById(_inMangaId);
        await Expect(inCard).ToBeVisibleAsync(new() { Timeout = 10000 });
        await inCard.Locator("a[href$='manga/" + _inMangaId + "']").First.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/new/manga/{_inMangaId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task NewApp_MangaList_OverlayClick_ShouldOpenReader()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga?q={Uri.EscapeDataString($"\"{_inTitle}\"")}");
        await WaitForListSettledAsync();

        var inCard = CardById(_inMangaId);
        await Expect(inCard).ToBeVisibleAsync(new() { Timeout = 10000 });
        await inCard.Locator(".manga-card-overlay-link").First.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/new/read/{_inMangaId}/1$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task NewApp_MangaList_ClearAll_ShouldResetSearchQuery()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga?q={Uri.EscapeDataString(_inTitle)}");
        await WaitForListSettledAsync();

        var clearAll = Page.Locator("button:has-text('Clear All')");
        await Expect(clearAll).ToBeVisibleAsync(new() { Timeout = 10000 });
        // BlazorApp renders SSR-then-hydrate. Click might be a no-op before WASM
        // attaches @onclick. Click and wait for the URL to update; retry once if needed.
        await clearAll.ClickAsync();
        try
        {
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/new/manga(\?(?!.*q=).*)?$"), new() { Timeout = 5000 });
        }
        catch (Microsoft.Playwright.PlaywrightException)
        {
            // Likely clicked before WASM hydrated. Wait a beat and retry.
            await Page.WaitForTimeoutAsync(1500);
            await clearAll.ClickAsync();
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/new/manga(\?(?!.*q=).*)?$"), new() { Timeout = 10000 });
        }
        Assert.That(Page.Url, Does.Not.Contain("q="), "Clear All should remove the search query parameter.");
    }

    [Test]
    public async Task NewApp_MangaList_SearchInputEnter_ShouldSetQueryParameter()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await WaitForListSettledAsync();

        var searchInput = Page.GetByTestId("search-suggestions-input");
        await Expect(searchInput).ToBeVisibleAsync();
        await searchInput.FillAsync(_inTitle);
        await searchInput.PressAsync("Enter");
        await WaitForListSettledAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]q="), new() { Timeout = 10000 });
        await Expect(CardById(_inMangaId)).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    [Test]
    public async Task NewApp_MangaList_CategoryBrowserSelect_ShouldApplyFilter()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Page.GetByTestId("browse-categories-btn").ClickAsync();
        await Expect(Page.GetByTestId("category-browser-table")).ToBeVisibleAsync(new() { Timeout = 10000 });

        var categorySearch = Page.GetByTestId("category-browser-search");
        await categorySearch.FillAsync(_categoryName);
        await Page.WaitForTimeoutAsync(700);

        var row = Page.Locator("tr", new() { HasText = _categoryName }).First;
        await Expect(row).ToBeVisibleAsync(new() { Timeout = 10000 });
        await row.GetByTestId("select-category-btn").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]cat={_categoryId}"), new() { Timeout = 10000 });
        await Expect(Page.Locator($"[data-testid='manga-card-{_inMangaId}']")).ToBeVisibleAsync(new() { Timeout = 10000 });
        await Expect(Page.Locator($"[data-testid='manga-card-{_outMangaId}']")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task NewApp_MangaList_Pagination_ShouldRenderWhenPageCountExceedsOne()
    {
        await SeedMangaBatchAsync("NEWAPP_PAGE", 110);

        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await WaitForListSettledAsync();

        var pagination = Page.Locator(".manga-grid-pagination");
        await Expect(pagination.First).ToBeVisibleAsync(new() { Timeout = 10000 });
        var count = await pagination.CountAsync();
        Assert.That(count, Is.GreaterThanOrEqualTo(1), "Pagination should be rendered when there are multiple pages.");
    }

    [Test]
    public async Task NewApp_MangaList_PageQuery_ShouldKeepPageInUrl()
    {
        await SeedMangaBatchAsync("NEWAPP_PAGEQ", 30);

        await Page.GotoAsync($"{GatewayUrl}/new/manga?q=NEWAPP_PAGEQ_{_uniqueId}&p=2");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]p=2"), new() { Timeout = 10000 });
    }
}
