using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class MetadataSelectionTests : PlaywrightFixture
    {
        [Test]
        public async Task Admin_CanSearchAndSelectMetadata()
        {
            // 1. Arrange: Create a manga
            await LoginAsAdminAsync();
            var mangaId = await CreateTestMangaAsync();

            // 2. Act: Go to detail page and open dialog
            await Page.GotoAsync($"{BaseUrl}/manga/{mangaId}");

            // Wait for "Find Metadata" button (Admin only)
            var findButton = Page.GetByTestId("find-metadata-btn");
            await Expect(findButton).ToBeVisibleAsync();
            await findButton.ClickAsync();

            // Verify Dialog opens
            var dialog = Page.Locator(".mud-dialog");
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(dialog).ToContainTextAsync("Find Metadata");

            // 3. Search (using Mock behavior setup in backend)
            // Backend mock returns results if query contains "One Piece"
            var searchInput = Page.GetByTestId("metadata-search-input");
            await searchInput.FillAsync("One Piece");
            await searchInput.PressAsync("Enter");

            // Wait for results
            var resultList = Page.GetByTestId("metadata-result-item");
            await Expect(resultList.First).ToBeVisibleAsync();
            await Expect(resultList.First).ToContainTextAsync("One Piece");

            // 4. Select a result
            await resultList.First.ClickAsync();

            // Dialog should close
            await Expect(dialog).Not.ToBeVisibleAsync();

            // 5. Verify page update
            // The mock result for "One Piece" has description starting with "Gold Roger..."
            var description = Page.Locator(".card-description");
            await Expect(description).ToContainTextAsync("Gold Roger");
        }


        [Test]
        public async Task Admin_SearchYieldsNoResults()
        {
            // 1. Arrange
            await LoginAsAdminAsync();
            var mangaId = await CreateTestMangaAsync();

            // 2. Act
            await Page.GotoAsync($"{BaseUrl}/manga/{mangaId}");
            await Page.GetByTestId("find-metadata-btn").ClickAsync();

            var searchInput = Page.GetByTestId("metadata-search-input");
            await searchInput.FillAsync("NoMatch");
            await Page.WaitForTimeoutAsync(500); // Wait for binding
            await searchInput.PressAsync("Enter");

            // 3. Assert
            await Expect(Page.Locator(".mud-alert")).ToContainTextAsync("No results found");
        }

        [Test]
        public async Task Admin_CanCancelMetadataDialog()
        {
            // 1. Arrange
            await LoginAsAdminAsync();
            var mangaId = await CreateTestMangaAsync();

            // 2. Act
            await Page.GotoAsync($"{BaseUrl}/manga/{mangaId}");
            await Page.GetByTestId("find-metadata-btn").ClickAsync();

            // Verify dialog is open
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();

            // Click Cancel
            await Page.GetByText("Cancel").ClickAsync();

            // 3. Assert
            await Expect(Page.Locator(".mud-dialog")).Not.ToBeVisibleAsync();

            // Verify description did NOT change
            var description = Page.Locator(".card-description");
            await Expect(description).ToContainTextAsync("Original Description");
        }

        private async Task<int> CreateTestMangaAsync()
        {
            var testMangaTitle = $"Metadata Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                Description = "Original Description"
            };

            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(createResponse.Ok, Is.True, "Failed to create test manga");

            var createdManga = await createResponse.JsonAsync();
            return createdManga?.GetProperty("mangaId").GetInt32() ?? 0;
        }
    }
}
