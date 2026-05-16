using System;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class MangaListUrlTests : PlaywrightFixture
    {
        [Test]
        public async Task Search_ShouldUpdateUrlQueryParam()
        {
            await Page.GotoAsync(BaseUrl + "/manga");

            // Search for "Naruto"
            await Page.GetByPlaceholder("Search manga...").FillAsync("Naruto");

            // Wait for URL to update (debounce is 300ms)
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]q=Naruto"));
        }

        [Test]
        public async Task DirectNavigation_WithQueryParam_ShouldFilterResults()
        {
            // Create a specific manga to find
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var testManga = new
            {
                title = $"UrlTest_{uniqueId}",
                path = "/app/test/url_manga",
                thumbnailPath = "/app/test/thumb.jpg"
            };
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = testManga });

            // Navigate directly to the search URL
            await Page.GotoAsync($"{BaseUrl}/manga?q={uniqueId}");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Verify the manga is visible
            await Expect(Page.Locator(".manga-card", new() { HasText = $"UrlTest_{uniqueId}" })).ToBeVisibleAsync();
        }

        [Test]
        public async Task Filters_ShouldUpdateUrlParams()
        {
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Open Sort dropdown and select Title A-Z
            await Page.Locator(".manga-sort-select").ClickAsync();
            await Page.Locator(".mud-list-item").Filter(new() { HasText = "Title A-Z" }).ClickAsync();

            // Verify URL has sort=title_asc
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]sort=title_asc"));

            // Change sort to Title Z-A
            await Page.Locator(".manga-sort-select").ClickAsync();
            await Page.Locator(".mud-list-item").Filter(new() { HasText = "Title Z-A" }).ClickAsync();

            // Verify URL has sort=title_desc
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]sort=title_desc"));
        }

        [Test]
        public async Task BrowserBack_ShouldRestoreState()
        {
            await Page.GotoAsync(BaseUrl + "/manga");

            // 1. Search for a specific existing manga (assuming seeded data or we create one)
            // Let's create one to be safely clickable
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var backTestTitle = $"BackTest{uniqueId}";
            var testManga = new
            {
                title = backTestTitle,
                path = "/app/test/back_manga",
                thumbnailPath = "/app/test/thumb.jpg"
            };
            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = testManga });
            Assert.That(createResponse.Ok, Is.True, "Failed to create manga for browser-back URL state test");

            // Search for it
            await Page.GetByPlaceholder("Search manga...").FillAsync(backTestTitle);

            // Wait for URL update
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q={backTestTitle}"));

            // 2. Click on the manga to go to details
            // Wait for card to appear
            var card = Page.Locator(".manga-card", new() { HasText = backTestTitle });
            await Expect(card).ToBeVisibleAsync();

            // Click details button (prevent navigation to reader by clicking button explicitly)
            await card.HoverAsync();
            var detailsButton = card.Locator(".manga-card-details-btn").First;
            await Expect(detailsButton).ToBeVisibleAsync();
            await detailsButton.ClickAsync();

            // Verify we navigated away
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/manga/\\d+"));

            // 3. Go Back
            await Page.GoBackAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Should be back to Search result
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q={backTestTitle}"));

            // Input should also reflect the search
            await Expect(Page.GetByPlaceholder("Search manga...")).ToHaveValueAsync(backTestTitle);
        }

        [Test]
        public async Task Pagination_ShouldUpdateUrlParam()
        {
            // Ensure enough manga exists for pagination (assuming page size 24)
            // This might be flaky if DB is empty, but IntegrationTestBase usually seeds data.
            // For robustness, we could rely on existing data or seed more if needed.
            // Verify that navigating to a specific page number updates the internal state and preserves the URL.
            // We don't need actual data to verify this, as the component should respect the URL parameter even if results are empty.

            var targetUrl = BaseUrl + "/manga?p=2";
            await Page.GotoAsync(targetUrl);

            // Allow component to load
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Verify URL is preserved (not redirected to p=1 automatically)
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]p=2"));

            // To be doubly sure, we can check if we can navigate back to p=1 (which won't happen if we were already identifying as p=1)
            // But since we can't see pagination controls (no data), we trust the URL check.

            // Now test switching parameters
            await Page.GetByPlaceholder("Search manga...").FillAsync("SearchTerm");
            // Search resets page to 1
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]q=SearchTerm"));
            // p=1 is default, so it should be removed from URL. Verify p=2 is gone.
            await Expect(Page).Not.ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]p=2"));
        }
    }
}
