using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class FavoritesE2ETests : PlaywrightFixture
    {
        private async Task PerformLogin()
        {
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            // Wait for redirect to home
            Assert.That(BaseUrl, Is.Not.Null, "BaseUrl should not be null");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl!.Replace(":80", "") + "/?$"));
        }

        [Test]
        public async Task FavoriteFlow_EndToEnd_ShouldSucceed()
        {
            Assert.That(ApiRequest, Is.Not.Null, "ApiRequest should not be null");
            // 1. Arrange: Create a manga and a category via API
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var testMangaTitle = $"E2E Favorite Manga {uniqueId}";
            var categoryName = $"E2E List {uniqueId}";

            await ApiRequest!.PostAsync("/api/Manga", new()
            {
                DataObject = new
                {
                    Title = testMangaTitle,
                    Path = "/app/MangaFolder/" + uniqueId,
                    ThumbnailPath = "/app/thumbnails/default.jpg"
                }
            });

            await ApiRequest!.PostAsync($"/api/favorites/categories?name={categoryName}");

            // 2. Act: Login and Navigate to Library
            await PerformLogin();
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // Wait for card to be visible
            var card = Page.Locator(".manga-card").Filter(new() { HasText = testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // 4. Assert: Verify heart icon is visible
            // Non-favorited manga should show favorite button
            await Expect(card.Locator("[data-testid='favorite-button']")).ToBeVisibleAsync();

            // 3. Open Favorite Dialog via favorite button
            var favoriteButton = card.Locator("[data-testid='favorite-button']");
            await favoriteButton.ClickAsync();

            // 4. Select category and Add
            await Expect(Page.Locator(".mud-dialog-title")).ToContainTextAsync("Add to Favorites");

            // Select our new category
            var option = Page.Locator(".mud-dialog-content .mud-list-item").Filter(new() { HasText = categoryName });
            await option.ScrollIntoViewIfNeededAsync();
            await option.DispatchEventAsync("click");

            // Click Add button in dialog
            await Page.Locator("button:has-text('Add')").ClickAsync(new LocatorClickOptions { Force = true });

            // Verify success snackbar
            await Expect(Page.Locator(".mud-snackbar")).ToContainTextAsync($"Added to {categoryName}");

            // 5. Verify on Favorites Page
            await Page.GotoAsync(BaseUrl + "/favorites");

            var expansionPanel = Page.Locator(".mud-expand-panel").Filter(new() { HasText = categoryName });
            await Expect(expansionPanel).ToBeVisibleAsync();

            // Expand the panel
            await expansionPanel.Locator(".mud-expand-panel-header").ClickAsync();

            // Wait for panel content to load
            await Page.WaitForTimeoutAsync(1000);

            // Verify manga inside the panel's content
            await Expect(expansionPanel.Locator(".mud-card-content")).ToContainTextAsync(testMangaTitle, new() { Timeout = 10000 });

            // 6. Cleanup: Delete category
            // The delete button is in the TitleContent of the expansion panel
            var deleteButton = expansionPanel.Locator(".mud-expand-panel-header .mud-icon-button").Last;
            await deleteButton.ClickAsync();

            // Confirm in message box
            await Page.Locator("button:has-text('Delete')").ClickAsync();

            // Verify success
            await Expect(Page.Locator(".mud-snackbar")).ToContainTextAsync("List deleted.");
            await Expect(expansionPanel).ToHaveCountAsync(0);
        }
    }
}
