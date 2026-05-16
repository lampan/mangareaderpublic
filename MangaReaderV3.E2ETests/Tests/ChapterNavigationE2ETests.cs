using System;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class ChapterNavigationE2ETests : PlaywrightFixture
    {
        private string? _testMangaId;
        private string? _testMangaTitle;

        [SetUp]
        public new async Task SetupAsync()
        {
            // Capture browser console logs
            Page.Console += (_, msg) => TestContext.Progress.WriteLine($"[Browser Console] {msg.Type}: {msg.Text}");

            await CreateTestMangaAsync();
            await MockMangaPagesAsync();
        }

        private async Task CreateTestMangaAsync()
        {
            // Create a test manga for reader navigation tests
            _testMangaTitle = $"Chapter Nav Test {Guid.NewGuid().ToString("N")[..8]}";
            var mangaDto = new
            {
                Title = _testMangaTitle,
                Description = "Test manga for chapter navigation.",
                Path = "/app/ChapterNavTest",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = DateTimeOffset.UtcNow,
                DateUpdated = DateTimeOffset.UtcNow,
                TotalPages = 5,
                MangaPages = new[]
                {
                    new { PageNumber = 1, PageImagePath = "page1.jpg" },
                    new { PageNumber = 2, PageImagePath = "page2.jpg" },
                    new { PageNumber = 3, PageImagePath = "page3.jpg" },
                    new { PageNumber = 4, PageImagePath = "page4.jpg" },
                    new { PageNumber = 5, PageImagePath = "page5.jpg" }
                }
            };

            var response = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(response.Ok, Is.True, $"Failed to create test manga. Status: {response.Status}");

            var json = await response.JsonAsync();
            if (json.HasValue && json.Value.TryGetProperty("mangaId", out var idProp))
            {
                _testMangaId = idProp.ToString();
            }
            Assert.That(_testMangaId, Is.Not.Null, "Failed to capture manga ID from response.");
        }

        private async Task MockMangaPagesAsync()
        {
            // Mock a 100x100 valid PNG (white square)
            var mockImage = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAGQAAABkCAYAAABw4pUZAAAABmJLR0QA/wD/AP+gvaeTAAAACXBIWXMAAAsTAAALEwEAmpwYAAAAB3RJTUUH5QgXFicS6F4pGAAAABl0RVh0Q29tbWVudABDcmVhdGVkIHdpdGggR0lNUFeBDhcAAAAOSURBVFhHY2AYBaNgOAYAAO0AAUXe9XkAAAAASUVORK5CYII=");

            await Page.RouteAsync("**/api/Manga/**/page/**", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, BodyBytes = mockImage, ContentType = "image/png" });
            });

            // Mock manga details
            await Page.RouteAsync($"**/api/Manga/{_testMangaId}", async route =>
            {
                var mangaDetails = new
                {
                    mangaId = int.Parse(_testMangaId!, System.Globalization.CultureInfo.InvariantCulture),
                    title = _testMangaTitle,
                    description = "Test manga for chapter navigation.",
                    totalPages = 5,
                    mangaAuthors = Array.Empty<object>()
                };
                await route.FulfillAsync(new()
                {
                    Status = 200,
                    Body = System.Text.Json.JsonSerializer.Serialize(mangaDetails),
                    ContentType = "application/json"
                });
            });

            // Mock pages list
            await Page.RouteAsync($"**/api/Manga/{_testMangaId}/pages", async route =>
            {
                var pages = new[]
                {
                    new { pageNumber = 1, fileName = "p1.jpg" },
                    new { pageNumber = 2, fileName = "p2.jpg" },
                    new { pageNumber = 3, fileName = "p3.jpg" },
                    new { pageNumber = 4, fileName = "p4.jpg" },
                    new { pageNumber = 5, fileName = "p5.jpg" }
                };
                var responseObj = new
                {
                    mangaId = int.Parse(_testMangaId!, System.Globalization.CultureInfo.InvariantCulture),
                    pages,
                    totalPages = 5
                };
                await route.FulfillAsync(new()
                {
                    Status = 200,
                    Body = System.Text.Json.JsonSerializer.Serialize(responseObj),
                    ContentType = "application/json"
                });
            });
        }

        [Test]
        public async Task Reader_ShouldNotShowChapterButtons_WhenNotInGroupAsync()
        {
            // Mock chapter group API to return 404 (not in any group)
            await Page.RouteAsync($"**/api/chapters/manga/{_testMangaId}", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 404,
                    Body = "{\"message\": \"Not found\"}",
                    ContentType = "application/json"
                });
            });

            // Act: Navigate to reader
            await Page.GotoAsync(BaseUrl + $"/read/{_testMangaId}/1");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForSelectorAsync(".reader-container");

            // Assert: Chapter nav buttons should NOT be visible
            var prevButton = Page.Locator("[data-testid='reader-prev-chapter-button']");
            var nextButton = Page.Locator("[data-testid='reader-next-chapter-button']");

            await Expect(prevButton).ToHaveCountAsync(0);
            await Expect(nextButton).ToHaveCountAsync(0);
        }

        [Test]
        public async Task Reader_ShouldLoadSuccessfully_AndShowBasicUIAsync()
        {
            // Mock chapter group API to return 404 (standalone manga)
            await Page.RouteAsync($"**/api/chapters/manga/{_testMangaId}", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 404,
                    Body = "{\"message\": \"Not found\"}",
                    ContentType = "application/json"
                });
            });

            // Act: Navigate to reader
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Assert: Basic reader elements should be present
            await Expect(Page.Locator(".reader-main")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=1 / 5")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Reader_ShouldNavigateBetweenPages_UsingKeyboardAsync()
        {
            // Mock chapter group API
            await Page.RouteAsync($"**/api/chapters/manga/{_testMangaId}", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 404,
                    Body = "{\"message\": \"Not found\"}",
                    ContentType = "application/json"
                });
            });

            // Navigate to reader
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Focus and click to enable keyboard navigation
            await Page.FocusAsync("#reader-container");
            await Page.Locator("#reader-container").ClickAsync(new LocatorClickOptions { Force = true });

            // Verify we're on page 1
            await Expect(Page).ToHaveURLAsync(ReaderPage1Regex());

            // Navigate to page 2
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(Page).ToHaveURLAsync(ReaderPage2Regex());

            // Navigate back to page 1
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Expect(Page).ToHaveURLAsync(ReaderPage1Regex());
        }

        [Test]
        public async Task Reader_ShouldNavigateBetweenPages_UsingClickZonesAsync()
        {
            // Mock chapter group API
            await Page.RouteAsync($"**/api/chapters/manga/{_testMangaId}", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 404,
                    Body = "{\"message\": \"Not found\"}",
                    ContentType = "application/json"
                });
            });

            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-page-image");

            var rightZone = Page.Locator("[data-testid='zone-right']");
            await rightZone.WaitForAsync(new() { State = WaitForSelectorState.Attached });

            // Click right zone to navigate to page 2
            await rightZone.ClickAsync(new() { Force = true });
            await Expect(Page).ToHaveURLAsync(ReaderPage2Regex());

            // Click left zone to navigate back to page 1
            await Page.Locator("[data-testid='zone-left']").ClickAsync(new() { Force = true });
            await Expect(Page).ToHaveURLAsync(ReaderPage1Regex());
        }

        [Test]
        public async Task Reader_TopBar_ShouldShowNavigationButtonsAsync()
        {
            // Mock chapter group API
            await Page.RouteAsync($"**/api/chapters/manga/{_testMangaId}", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 404,
                    Body = "{\"message\": \"Not found\"}",
                    ContentType = "application/json"
                });
            });

            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Show UI by clicking middle zone
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });

            var topBar = Page.Locator(".reader-top-bar");
            await Expect(topBar).ToHaveClassAsync(VisibleRegex());

            // Home and Back buttons should be visible
            await Expect(Page.GetByTestId("reader-home-button")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("reader-back-button")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Reader_BackButton_ShouldNavigateToDetailPageAsync()
        {
            // Mock chapter group API
            await Page.RouteAsync($"**/api/chapters/manga/{_testMangaId}", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 404,
                    Body = "{\"message\": \"Not found\"}",
                    ContentType = "application/json"
                });
            });

            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Show UI
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });

            // Click back button
            await Page.GetByTestId("reader-back-button").GetByRole(AriaRole.Button).ClickAsync();

            // Should navigate to manga detail page
            await Expect(Page).ToHaveURLAsync(MangaDetailRegex());
        }

        [System.Text.RegularExpressions.GeneratedRegex(".*/read/\\d+/1$")]
        private static partial System.Text.RegularExpressions.Regex ReaderPage1Regex();

        [System.Text.RegularExpressions.GeneratedRegex(".*/read/\\d+/2$")]
        private static partial System.Text.RegularExpressions.Regex ReaderPage2Regex();

        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex VisibleRegex();

        [System.Text.RegularExpressions.GeneratedRegex(".*/manga/\\d+$")]
        private static partial System.Text.RegularExpressions.Regex MangaDetailRegex();
    }
}
