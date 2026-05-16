using System.Text.Json;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

[TestFixture]
[Category("E2E")]
public class HtmxMangaListE2ETests : PlaywrightFixture
{
    protected override Task PerformAutoLoginAsync() => LoginAsAdminHtmxAsync();

    private string _uniqueId = string.Empty;
    private string _mangaInCategoryTitle = string.Empty;
    private string _mangaOutCategoryTitle = string.Empty;
    private string _mangaInCategoryId = string.Empty;
    private int _categoryId;
    private string _detailHref = string.Empty;

    private async Task SeedPaginationMangaAsync(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var manga = new
            {
                title = $"HTMX_Pageing_{_uniqueId}_{i:D2}",
                description = "HTMX pagination test",
                path = $"/app/htmx/pagination/{_uniqueId}/{i:D2}",
                dateAdded = DateTimeOffset.UtcNow.AddMinutes(-i),
                dateUpdated = DateTimeOffset.UtcNow.AddMinutes(-i),
                totalPages = 3
            };

            var resp = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = manga });
            Assert.That(resp.Ok, Is.True, $"Failed to create pagination seed manga #{i}. Status: {resp.Status}");
        }
    }

    [SetUp]
    public new async Task SetupAsync()
    {
        await Page.AddInitScriptAsync("""
            () => {
                try { localStorage.removeItem('htmx_manga_list_state_v1'); } catch {}
            }
            """);

        _uniqueId = Guid.NewGuid().ToString("N")[..8];
        _mangaInCategoryTitle = $"HTMX_InCat_{_uniqueId}";
        _mangaOutCategoryTitle = $"HTMX_OutCat_{_uniqueId}";

        var categoryName = $"HTMX_Category_{_uniqueId}";
        var ensureResponse = await ApiRequest!.PostAsync("/api/manga/categories/ensure", new()
        {
            DataObject = new List<string> { categoryName }
        });
        Assert.That(ensureResponse.Ok, Is.True, $"Failed to ensure category. Status: {ensureResponse.Status}");

        var ensureJson = await ensureResponse.JsonAsync();
        Assert.That(ensureJson.HasValue, Is.True, "Category ensure response was empty.");
        Assert.That(ensureJson.Value.TryGetProperty("categoryId", out var categoryIdProp), Is.True, "categoryId missing in ensure response.");
        _categoryId = categoryIdProp.GetInt32();

        var mangaInCategory = new
        {
            title = _mangaInCategoryTitle,
            description = "HTMX category filter test in-category",
            path = $"/app/htmx/{_uniqueId}/in",
            dateAdded = DateTimeOffset.UtcNow,
            dateUpdated = DateTimeOffset.UtcNow,
            totalPages = 3,
            categoryId = _categoryId
        };

        var mangaOutCategory = new
        {
            title = _mangaOutCategoryTitle,
            description = "HTMX category filter test out-category",
            path = $"/app/htmx/{_uniqueId}/out",
            dateAdded = DateTimeOffset.UtcNow,
            dateUpdated = DateTimeOffset.UtcNow,
            totalPages = 3
        };

        var inResp = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaInCategory });
        Assert.That(inResp.Ok, Is.True, $"Failed to create in-category manga. Status: {inResp.Status}");
        var inJson = await inResp.JsonAsync();
        Assert.That(inJson.HasValue, Is.True, "In-category manga response was empty.");
        Assert.That(inJson.Value.TryGetProperty("mangaId", out var inId), Is.True, "In-category manga response missing mangaId.");
        _mangaInCategoryId = inId.ToString();
        _detailHref = $"/Manga/Detail/{_mangaInCategoryId}";

        var outResp = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaOutCategory });
        Assert.That(outResp.Ok, Is.True, $"Failed to create out-category manga. Status: {outResp.Status}");
    }

    [Test]
    public async Task Htmx_ThumbnailClick_ShouldOpenReader()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var detailsLink = Page.Locator($"a[href$='{_detailHref}']").First;
        await Expect(detailsLink).ToBeVisibleAsync(new() { Timeout = 10000 });
        var card = detailsLink.Locator("xpath=ancestor::article[contains(@class,'manga-card')]");
        await Expect(card).ToBeVisibleAsync(new() { Timeout = 10000 });

        await card.Locator(".thumbnail-container a[aria-label^='Read ']").First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/htmx/read/\d+/1$", System.Text.RegularExpressions.RegexOptions.IgnoreCase), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_SortDirectionToggle_ShouldSwitchBothWays()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var sortSelect = Page.Locator("select[name='sortBy']");
        await Expect(sortSelect).ToBeVisibleAsync();

        await sortSelect.SelectOptionAsync("dateAdded_asc");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]sortBy=dateAdded_asc"), new() { Timeout = 10000 });

        await sortSelect.SelectOptionAsync("dateAdded_desc");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]sortBy=dateAdded_desc"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_CategoryFilter_ShouldFilterMangaCards()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Page.EvaluateAsync(
            @"(id) => {
                const hidden = document.getElementById('category-id-hidden');
                if (!hidden) throw new Error('category-id-hidden not found');
                hidden.value = String(id);
                if (window.htmx) window.htmx.trigger(hidden, 'change');
            }",
            _categoryId);

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]categoryId={_categoryId}"), new() { Timeout = 10000 });

        await Expect(Page.Locator(".manga-card", new() { HasText = _mangaInCategoryTitle })).ToBeVisibleAsync();
        await Expect(Page.Locator(".manga-card", new() { HasText = _mangaOutCategoryTitle })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Htmx_DetailsButton_ShouldOpenCanonicalDetailRoute()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var detailsLink = Page.Locator($"a[href$='{_detailHref}']").First;
        await Expect(detailsLink).ToBeVisibleAsync(new() { Timeout = 10000 });
        await detailsLink.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/(manga/|Manga/Detail/){_mangaInCategoryId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_ClearFilters_ShouldResetToDefaultListUrl()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Page.EvaluateAsync(
            @"(id) => {
                const hidden = document.getElementById('category-id-hidden');
                if (!hidden) throw new Error('category-id-hidden not found');
                hidden.value = String(id);
                if (window.htmx) window.htmx.trigger(hidden, 'change');
            }",
            _categoryId);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]categoryId={_categoryId}"), new() { Timeout = 10000 });

        var clearBtn = Page.Locator("a:has-text('Clear')");
        await Expect(clearBtn).ToBeVisibleAsync();
        await clearBtn.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/htmx/(manga|Manga|Manga/Index)(\?.*)?$"), new() { Timeout = 10000 });
        Assert.That(Page.Url, Does.Not.Contain("categoryId="), "Clear should remove selected category filter.");
    }

    [Test]
    public async Task Htmx_Pagination_ClickPage2_ShouldChangeUrlAndActivePage()
    {
        await SeedPaginationMangaAsync(30);

        await Page.GotoAsync($"{GatewayUrl}/htmx/manga?pageSize=12");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var page2Btn = Page.Locator(".join-item", new() { HasText = "2" }).First;
        await Expect(page2Btn).ToBeVisibleAsync(new() { Timeout = 10000 });
        await page2Btn.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]pageNumber=2"), new() { Timeout = 10000 });
        await Expect(Page.Locator(".join-item.btn-primary", new() { HasText = "2" }).First).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_Pagination_PageSwitch_ShouldKeepDisplaySettingsInUrl()
    {
        await SeedPaginationMangaAsync(30);

        await Page.GotoAsync($"{GatewayUrl}/htmx/manga?pageSize=12&thumbScale=90&gridGap=12&cardWidth=170");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var page2Btn = Page.Locator(".join-item", new() { HasText = "2" }).First;
        await Expect(page2Btn).ToBeVisibleAsync(new() { Timeout = 10000 });
        await page2Btn.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]pageNumber=2"), new() { Timeout = 10000 });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]pageSize=12"), new() { Timeout = 10000 });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]thumbScale=90"), new() { Timeout = 10000 });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]gridGap=12"), new() { Timeout = 10000 });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]cardWidth=170"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_DisplaySettings_ClearFilters_ShouldKeepDisplaySettings()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var displayButton = Page.Locator("button[title='Display settings']");
        await displayButton.ClickAsync();

        var pageSizeSelect = Page.Locator("select[name='pageSize']");
        await Expect(pageSizeSelect).ToBeVisibleAsync();
        await pageSizeSelect.SelectOptionAsync("48");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]pageSize=48"), new() { Timeout = 10000 });

        var searchInput = Page.Locator("input[name='search']");
        await searchInput.FillAsync(_mangaInCategoryTitle);
        await searchInput.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]search="), new() { Timeout = 10000 });

        var clearBtn = Page.Locator("#clear-filters-btn");
        await Expect(clearBtn).ToBeVisibleAsync();
        await clearBtn.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]pageSize=48"), new() { Timeout = 10000 });
        Assert.That(Page.Url, Does.Not.Contain("search="), "Clear filters should remove only filter params.");
    }

    [Test]
    public async Task Htmx_DisplaySettings_State_ShouldPersistAcrossDetailRoundTrip()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var displayButton = Page.Locator("button[title='Display settings']");
        await displayButton.ClickAsync();
        var cardWidthSlider = Page.Locator("input[name='cardWidth']");
        await Expect(cardWidthSlider).ToBeVisibleAsync();
        await cardWidthSlider.FillAsync("260");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]cardWidth=260"), new() { Timeout = 10000 });

        await Page.GotoAsync($"{GatewayUrl}/htmx/manga?cardWidth=260");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var detailsLink = Page.Locator($"a[href$='{_detailHref}']").First;
        await Expect(detailsLink).ToBeVisibleAsync(new() { Timeout = 10000 });
        await detailsLink.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/(manga/|Manga/Detail/){_mangaInCategoryId}$"), new() { Timeout = 10000 });

        await Page.GoBackAsync();
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*[?&]cardWidth=260"), new() { Timeout = 10000 });
        await Expect(Page.Locator($"a[href$='{_detailHref}']").First).ToBeVisibleAsync(new() { Timeout = 10000 });
    }
}
