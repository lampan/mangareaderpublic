using System.Text.Json;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

[TestFixture]
[Category("E2E")]
public class NewAppReaderE2ETests : PlaywrightFixture
{
    protected override Task PerformAutoLoginAsync() => LoginAsAdminNewAppAsync();

    private string? _testMangaId;
    private string? _testMangaTitle;

    [SetUp]
    public new async Task SetupAsync()
    {
        await CreateReaderTestMangaAsync();
        await MockReaderApiRoutesAsync();
    }

    private async Task CreateReaderTestMangaAsync()
    {
        _testMangaTitle = $"NewApp Reader Test {Guid.NewGuid()}";
        var mangaDto = new
        {
            Title = _testMangaTitle,
            Description = "Reader behavior verification",
            Path = "/app/NewAppReaderManga",
            ThumbnailPath = "/app/thumbnails/default.jpg",
            DateAdded = DateTimeOffset.UtcNow,
            DateUpdated = DateTimeOffset.UtcNow,
            TotalPages = 3,
            MangaPages = new[]
            {
                new { PageNumber = 1, PageImagePath = "page1.jpg" },
                new { PageNumber = 2, PageImagePath = "page2.jpg" },
                new { PageNumber = 3, PageImagePath = "page3.jpg" }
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

        await Page.RouteAsync("**/api/Manga/**/page/**", async route =>
        {
            await route.FulfillAsync(new() { Status = 200, BodyBytes = mockImage, ContentType = "image/png" });
        });

        await Page.RouteAsync($"**/api/Manga/{_testMangaId}", async route =>
        {
            var mangaDetails = new
            {
                mangaId = int.Parse(_testMangaId!, System.Globalization.CultureInfo.InvariantCulture),
                title = _testMangaTitle,
                description = "Reader behavior verification",
                totalPages = 3
            };

            await route.FulfillAsync(new()
            {
                Status = 200,
                Body = JsonSerializer.Serialize(mangaDetails),
                ContentType = "application/json"
            });
        });

        await Page.RouteAsync($"**/api/Manga/{_testMangaId}/pages", async route =>
        {
            var pages = new[]
            {
                new { pageNumber = 1, fileName = "p1.jpg" },
                new { pageNumber = 2, fileName = "p2.jpg" },
                new { pageNumber = 3, fileName = "p3.jpg" }
            };

            var responseObj = new
            {
                mangaId = int.Parse(_testMangaId!, System.Globalization.CultureInfo.InvariantCulture),
                pages,
                totalPages = 3
            };

            await route.FulfillAsync(new()
            {
                Status = 200,
                Body = JsonSerializer.Serialize(responseObj),
                ContentType = "application/json"
            });
        });
    }

    [Test]
    public async Task NewApp_Reader_LongStrip_ShouldExposePageIndexAttributes()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/read/{_testMangaId}/1");
        await Page.WaitForSelectorAsync(".reader-container");

        await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
        await Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button).ClickAsync();
        await Page.GetByText("Long Strip").ClickAsync();
        await Page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

        var first = Page.Locator(".webtoon-reader-strip img[data-page-index='1']");
        var second = Page.Locator(".webtoon-reader-strip img[data-page-index='2']");
        var third = Page.Locator(".webtoon-reader-strip img[data-page-index='3']");

        await Expect(first).ToBeVisibleAsync();
        await Expect(second).ToBeVisibleAsync();
        await Expect(third).ToBeVisibleAsync();
    }

    [Test]
    public async Task NewApp_Reader_WheelBoundary_ShouldNavigateToNextPage()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/read/{_testMangaId}/1");
        await Page.WaitForSelectorAsync(".reader-main");

        await Page.EvaluateAsync(@"() => {
            const main = document.querySelector('.reader-main');
            if (!main) return;
            for (let i = 0; i < 3; i++) {
                main.dispatchEvent(new WheelEvent('wheel', { deltaY: 120, bubbles: true, cancelable: true }));
            }
        }");

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/new/read/{_testMangaId}/2$"), new() { Timeout = 10000 });
    }
}
