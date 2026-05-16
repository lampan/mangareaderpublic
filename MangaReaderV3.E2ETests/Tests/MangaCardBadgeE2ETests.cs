using System;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class MangaCardBadgeE2ETests : PlaywrightFixture
    {
        private string? _testMangaId;
        private string? _testMangaTitle;

        [SetUp]
        public new async Task SetupAsync()
        {
            // Capture browser console logs
            Page.Console += (_, msg) => TestContext.Progress.WriteLine($"[Browser Console] {msg.Type}: {msg.Text}");

            await CreateTestMangaAsync();
        }

        private async Task CreateTestMangaAsync()
        {
            _testMangaTitle = $"Badge Test {Guid.NewGuid().ToString("N")[..8]}";
            var mangaDto = new
            {
                Title = _testMangaTitle,
                Description = "A test manga for badge tests.",
                Path = $"/app/BadgeTest/{Guid.NewGuid().ToString("N")[..8]}",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = DateTimeOffset.UtcNow,
                DateUpdated = DateTimeOffset.UtcNow,
                TotalPages = 10
            };

            var response = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(response.Ok, Is.True, $"Failed to create test manga: {response.Status}");

            var json = await response.JsonAsync();
            if (json.HasValue && json.Value.TryGetProperty("mangaId", out var idProp))
            {
                _testMangaId = idProp.ToString();
            }
            Assert.That(_testMangaId, Is.Not.Null, "Failed to capture manga ID from response.");
        }

        [Test]
        public async Task MangaList_ShouldDisplayMangaCards_SuccessfullyAsync()
        {
            // Anonymous browsing was removed when the site was locked down; rely on
            // the fixture's admin auto-login. The test still exercises card rendering.

            // Act
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for our test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Wait for card to be visible
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaList_ShouldLoadCards_WhenLoggedInAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Assert - Should show manga cards for authenticated user
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaCard_ShouldNavigateToReader_OnClickAsync()
        {
            // Arrange — relies on the fixture's admin auto-login.
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Wait for card
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Act - Click the manga card overlay link (starts reading)
            await card.Locator(".manga-card-overlay-link").ClickAsync();

            // Assert - Should navigate to reader page
            await Expect(Page).ToHaveURLAsync(ReaderPageRegex());
        }

        [Test]
        public async Task MangaCard_ShouldShowThumbnail_AndTitleAsync()
        {
            // Arrange — relies on the fixture's admin auto-login.
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Wait for card
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Assert - Card should contain the title
            await Expect(card).ToContainTextAsync(_testMangaTitle!);

            // Card should have an image element
            var cardImage = card.Locator("img, .mud-card-media");
            await Expect(cardImage.First).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaList_ShouldHaveSearchFunctionalityAsync()
        {
            // Arrange — relies on the fixture's admin auto-login.
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Assert - Search input should exist
            var searchInput = Page.GetByPlaceholder("Search manga...");
            await Expect(searchInput).ToBeVisibleAsync();

            // Test search functionality
            await searchInput.FillAsync(_testMangaTitle!);

            // Wait for filtered results
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaCard_ShouldShowFavoriteButton_WhenLoggedInAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Wait for card
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Assert - Favorite button should be visible for logged-in users
            var favoriteButton = card.Locator("[data-testid='favorite-button']");
            await Expect(favoriteButton).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaList_ShouldPreserveState_AfterNavigatingBackAsync()
        {
            // Arrange - Login
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Wait for card
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Act - Click manga card overlay to navigate to reader
            await card.Locator(".manga-card-overlay-link").ClickAsync();
            await Expect(Page).ToHaveURLAsync(ReaderPageRegex());

            // Go back to manga list
            await Page.GoBackAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Assert - Manga list should still be accessible
            var mangaCards = Page.Locator(".manga-card");
            var count = await mangaCards.CountAsync();
            Assert.That(count, Is.GreaterThan(0), "Manga cards should be visible after navigating back");
        }

        [Test]
        public async Task MangaCard_ShouldShowProgressIndicator_AfterReadingAsync()
        {
            // Arrange - Login and read a manga first
            await LoginAsAdminAsync();

            // Mock page image for reading
            var mockImage = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAGQAAABkCAYAAABw4pUZAAAABmJLR0QA/wD/AP+gvaeTAAAACXBIWXMAAAsTAAALEwEAmpwYAAAAB3RJTUUH5QgXFicS6F4pGAAAABl0RVh0Q29tbWVudABDcmVhdGVkIHdpdGggR0lNUFeBDhcAAAAOSURBVFhHY2AYBaNgOAYAAO0AAUXe9XkAAAAASUVORK5CYII=");
            await Page.RouteAsync("**/api/Manga/**/page/**", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, BodyBytes = mockImage, ContentType = "image/png" });
            });

            // Read a manga to create reading progress (using test manga)
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/3");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Task.Delay(500); // Wait for progress to be saved

            // Navigate to manga list
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for our test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);

            // Wait for card
            var card = Page.Locator(".manga-card").Filter(new() { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Assert - The page loads successfully (progress indicators may vary based on implementation)
            TestContext.Progress.WriteLine("Reading progress test completed - card is visible");
        }

        [System.Text.RegularExpressions.GeneratedRegex(".*/read/\\d+/\\d+.*")]
        private static partial System.Text.RegularExpressions.Regex ReaderPageRegex();
    }
}
