using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class ThumbnailTests : PlaywrightFixture
    {
        [Test]
        public async Task MangaThumbnails_ShouldLoadSuccessfully()
        {
            // Arrange
            // 1. Create a manga that definitely has a thumbnail path (using API)
            // Note: In real scenarios, we'd upload an image. Here we use the default or a file present in the container.
            // For now, we seed a manga and check if the frontend TRIES to load it.
            var testMangaTitle = $"Thumbnail Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow
            };
            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(createResponse.Ok, Is.True, "Failed to create manga for thumbnail test");

            // Act
            await Page.GotoAsync(BaseUrl + "/manga");

            // Search for the specific manga to ensure it's visible even with pagination
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // Assert
            // Find the manga card
            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Verify thumbnail is present within the card
            var thumbnail = card.Locator(".manga-card-thumbnail");
            await Expect(thumbnail).ToBeVisibleAsync();
        }

        [Test]
        public async Task DetailsButton_ShouldNavigateToDetails()
        {
            // Arrange
            var testMangaTitle = $"Details Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow
            };
            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(createResponse.Ok, Is.True);

            // Act
            await Page.GotoAsync(BaseUrl + "/manga");

            // Search for the specific manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // Find the manga card
            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Hover over the card to reveal the Details button
            await card.HoverAsync();

            // Find and click the Details button within the card
            var detailsButton = card.GetByTestId("details-button");
            await Expect(detailsButton).ToBeVisibleAsync();

            // Click and wait for navigation to complete
            await detailsButton.ClickAsync();

            // Wait for navigation with longer timeout
            await Expect(Page).ToHaveURLAsync(
                new System.Text.RegularExpressions.Regex(".*/manga/\\d+"),
                new() { Timeout = 10000 });

            // Verify content on details page (Description should be present)
            await Expect(Page.Locator(".card-description")).ToBeVisibleAsync();
            // Optional: If we knew the description text, we could assert it here
            // But checking for the container is sufficient proof it's rendered.
        }

        [Test]
        public async Task MangaCard_ShouldShowHoverEffects()
        {
            // Arrange
            var testMangaTitle = $"Hover Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow
            };
            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(createResponse.Ok, Is.True);

            // Act
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Verify the bottom overlay with title is always visible
            var bottomOverlay = card.Locator(".manga-card-overlay-bottom");
            await Expect(bottomOverlay).ToBeVisibleAsync();

            var title = card.Locator(".manga-card-title");
            await Expect(title).ToBeVisibleAsync();
            await Expect(title).ToHaveTextAsync(testMangaTitle);

            // Hover to reveal additional elements
            await card.HoverAsync();

            // Verify the top overlay with author becomes visible on hover
            var topOverlay = card.Locator(".manga-card-overlay-top");
            await Expect(topOverlay).ToBeVisibleAsync();

            // Verify the actions (Read button) become visible on hover
            var actions = card.Locator(".manga-card-actions");
            await Expect(actions).ToBeVisibleAsync();
        }
    }
}