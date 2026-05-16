using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using MangaReaderV3.E2ETests.Fixtures;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class ReaderMockTests : PlaywrightFixture
    {
        [Test]
        public async Task Reader_ShouldHandleAllUIInteractions_WithMockedBackend()
        {
            // 1. Mock API Responses
            await Page.RouteAsync("**/api/Manga/1*", async route =>
            {
                var mangaDetails = new
                {
                    mangaId = 1,
                    title = "Mocked Manga Title",
                    description = "Mock Description",
                    totalPages = 3,
                    mangaAuthors = new[] { new { name = "Mocked Author" } }
                };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(mangaDetails), ContentType = "application/json" });
            });

            await Page.RouteAsync("**/api/Manga/1/pages", async route =>
            {
                var pages = new[] {
                    new { pageNumber = 1, width = 800, height = 1200 },
                    new { pageNumber = 2, width = 800, height = 1200 },
                    new { pageNumber = 3, width = 800, height = 1200 }
                };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(new { totalPages = 3, pages }), ContentType = "application/json" });
            });

            await Page.RouteAsync("**/api/Manga/**/page/**", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "", ContentType = "image/jpeg" });
            });

            // 2. Navigate to reader
            await Page.GotoAsync($"{BaseUrl}/read/1/1");

            // Wait for Title to show
            await Expect(Page.Locator("#reader-manga-title")).ToContainTextAsync("Mocked Manga Title");

            // 3. Test Hover Top Zone -> Top Bar visibility
            var topBar = Page.Locator(".reader-top-bar");
            var topHoverZone = Page.Locator(".reader-hover-zone-top");

            // Initially top bar is hidden (transform: translateY(-100%))
            // Playwright's ToBeVisibleAsync might be tricky with transforms if visibility:hidden or display:none isn't used.
            // But we can check if it's in the viewport or its bounding box.
            await topHoverZone.HoverAsync();
            // Just verifying it doesn't crash. We'll use the hover to click settings later.

            // 4. Test UI Toggle (Middle Click) -> Bottom Bar
            var middleZone = Page.Locator(".zone-middle");
            var bottomBar = Page.Locator(".reader-bottom-bar");

            // Default is hidden
            await Expect(bottomBar).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("hidden"));

            await middleZone.ClickAsync();
            await Expect(bottomBar).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("visible"));

            await middleZone.ClickAsync();
            await Expect(bottomBar).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("hidden"));

            // 5. Test Navigation Zones
            var rightZone = Page.Locator(".zone-right");
            await rightZone.ClickAsync();
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/read/1/2$"));

            // 6. Test Options / Fit Mode
            // Hover top to make bar visible so button is clickable
            await topHoverZone.HoverAsync();
            var settingsButton = Page.Locator("#reader-settings-menu");
            await settingsButton.ClickAsync();

            var fitWidthItem = Page.Locator("#fit-width");
            await Expect(fitWidthItem).ToBeVisibleAsync();
            await fitWidthItem.ClickAsync();

            var mainContainer = Page.Locator(".reader-main");
            await Expect(mainContainer).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("fit-width"));

            // 7. Test Back Button
            await topHoverZone.HoverAsync();
            var backButton = Page.Locator(".reader-top-bar .mud-icon-button").First;
            await backButton.ClickAsync();

            // Navigates to /manga/1
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($"/manga/1$"));
        }
    }
}
