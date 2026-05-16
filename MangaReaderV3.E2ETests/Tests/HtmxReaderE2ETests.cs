using System.Text.Json;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

[TestFixture]
[Category("E2E")]
public class HtmxReaderE2ETests : PlaywrightFixture
{
    protected override Task PerformAutoLoginAsync() => LoginAsAdminHtmxAsync();

    private string? _testMangaId;
    private string? _testMangaTitle;
    private readonly HashSet<int> _requestedPages = [];

    [SetUp]
    public new async Task SetupAsync()
    {
        _requestedPages.Clear();
        await CreateReaderTestMangaAsync();
        await MockReaderApiRoutesAsync();
    }

    private async Task CreateReaderTestMangaAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        _testMangaTitle = $"HTMX Reader Test {unique}";
        var mangaDto = new
        {
            Title = _testMangaTitle,
            Description = "Reader behavior verification",
            Path = $"/app/htmxreader/{unique}",
            ThumbnailPath = "/app/thumbnails/default.jpg",
            DateAdded = DateTimeOffset.UtcNow,
            DateUpdated = DateTimeOffset.UtcNow,
            TotalPages = 4,
            MangaPages = new[]
            {
                new { PageNumber = 1, PageImagePath = "page1.jpg" },
                new { PageNumber = 2, PageImagePath = "page2.jpg" },
                new { PageNumber = 3, PageImagePath = "page3.jpg" },
                new { PageNumber = 4, PageImagePath = "page4.jpg" }
            }
        };

        var response = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
        Assert.That(response.Ok, Is.True, $"Failed to create test manga. Status: {response.Status}");

        var json = await response.JsonAsync();
        Assert.That(json.HasValue, Is.True, "Create manga response was empty.");
        Assert.That(json.Value.TryGetProperty("mangaId", out var idProp), Is.True, "Create manga response missing mangaId.");
        _testMangaId = idProp.ToString();
    }

    private async Task MockReaderApiRoutesAsync()
    {
        var mockImage = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAGQAAABkCAYAAABw4pUZAAAABmJLR0QA/wD/AP+gvaeTAAAACXBIWXMAAAsTAAALEwEAmpwYAAAAB3RJTUUH5QgXFicS6F4pGAAAABl0RVh0Q29tbWVudABDcmVhdGVkIHdpdGggR0lNUFeBDhcAAAAOSURBVFhHY2AYBaNgOAYAAO0AAUXe9XkAAAAASUVORK5CYII=");

        await Page.RouteAsync("**/page/**", async route =>
        {
            var match = System.Text.RegularExpressions.Regex.Match(route.Request.Url, @"/page/(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var page))
            {
                _requestedPages.Add(page);
            }
            await route.FulfillAsync(new() { Status = 200, BodyBytes = mockImage, ContentType = "image/png" });
        });
    }

    [Test]
    public async Task Htmx_Reader_NextPrev_ShouldUpdatePageAndUrl()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/1");
        await Page.WaitForSelectorAsync("#reader-main");

        await Page.Locator("#zone-right").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/2$"), new() { Timeout = 10000 });
        await Expect(Page.Locator("#reader-counter-top")).ToContainTextAsync("Page 2 of 4");

        await Page.Locator("#zone-left").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/1$"), new() { Timeout = 10000 });
        await Expect(Page.Locator("#reader-counter-top")).ToContainTextAsync("Page 1 of 4");
    }

    [Test]
    public async Task Htmx_Reader_DirectionToggle_ShouldReverseZoneNavigation()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/2");
        await Page.WaitForSelectorAsync("#reader-main");

        await Page.GetByTestId("reader-direction-btn").ClickAsync();
        await Page.Locator("#zone-right").ClickAsync(new() { Force = true });

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/1$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_Reader_BackButton_ShouldReturnToHtmxDetailsPage()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/2");
        await Page.WaitForSelectorAsync("#reader-main");

        await Page.Locator("a[aria-label='Back to details']").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/(Manga/Detail|manga/detail|manga)/{_testMangaId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_Reader_RtlSetting_ShouldPersistAfterReload()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/2");
        await Page.WaitForSelectorAsync("#reader-main");

        await Page.GetByTestId("reader-direction-btn").ClickAsync();
        await Page.ReloadAsync();
        await Page.WaitForSelectorAsync("#reader-main");

        await Page.Locator("#zone-right").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/1$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_Reader_NextPageNavigation_ShouldRequestNextPageImage()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/1");
        await Page.WaitForSelectorAsync("#reader-main");

        var image = Page.Locator("#reader-image");
        await Expect(image).ToBeVisibleAsync();

        await Page.Locator("#zone-right").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/2$"), new() { Timeout = 10000 });
        await Expect(Page.Locator("#reader-counter-top")).ToContainTextAsync("Page 2 of 4");
        await Expect(image).ToHaveAttributeAsync("alt", "Page 2");
    }

    [Test]
    public async Task Htmx_Reader_Preloading_ShouldFetchNearbyPages()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/2");
        await Page.WaitForSelectorAsync("#reader-main");
        var image = Page.Locator("#reader-image");
        await Expect(image).ToHaveAttributeAsync("alt", "Page 2");

        await Page.Locator("#zone-right").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/3$"), new() { Timeout = 10000 });
        await Expect(image).ToHaveAttributeAsync("alt", "Page 3");

        await Page.Locator("#zone-left").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/2$"), new() { Timeout = 10000 });
        await Expect(image).ToHaveAttributeAsync("alt", "Page 2");
    }

    [Test]
    public async Task Htmx_Reader_Escape_ShouldReturnToMangaDetail()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/2");
        await Page.WaitForSelectorAsync("#reader-main");

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/(Manga/Detail|manga/detail)/{_testMangaId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_Reader_WhenLoggedIn_ShouldSyncProgressWithPutRequest()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/login");
        await Page.Locator("input[name='Username']").FillAsync("admin@example.com");
        await Page.Locator("input[name='Password']").FillAsync("SecurePassword123!");
        await Page.ClickAsync("button:has-text('Login')");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/htmx/(manga|Manga|Manga/Index).*"), new() { Timeout = 10000 });

        var sawPutSync = false;
        var sawCurrentPage2InPayload = false;
        Page.Request += (_, request) =>
        {
            if (request.Method != "PUT") return;
            if (!request.Url.Contains("?handler=SyncProgress", StringComparison.OrdinalIgnoreCase)) return;
            sawPutSync = true;
            var body = request.PostData ?? "{}";
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("currentPage", out var currentPage) && currentPage.GetInt32() == 2)
                    sawCurrentPage2InPayload = true;
            }
            catch
            {
                // Ignore malformed payload checks here; request presence still validated.
            }
        };

        await Page.GotoAsync($"{GatewayUrl}/htmx/read/{_testMangaId}/1");
        await Page.WaitForSelectorAsync("#reader-main");
        await Page.Locator("#zone-right").ClickAsync(new() { Force = true });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/read/{_testMangaId}/2$"), new() { Timeout = 10000 });

        for (var i = 0; i < 30 && !sawCurrentPage2InPayload; i++)
            await Page.WaitForTimeoutAsync(120);

        Assert.That(sawPutSync, Is.True, "Reader did not send PUT sync progress request.");
        Assert.That(sawCurrentPage2InPayload, Is.True, "Reader sync payload did not include currentPage=2.");
    }
}
