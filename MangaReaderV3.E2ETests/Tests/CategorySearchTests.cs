using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class CategorySearchTests : PlaywrightFixture
    {
        [Test]
        public async Task CategoryFilter_Selection_ShouldFilterMangaAsync()
        {
            // Arrange: Ensure Category exists
            var categoryName = $"CategoryCheck_{Guid.NewGuid():N}";
            var ensureResponse = await ApiRequest.PostAsync("/api/manga/categories/ensure", new()
            {
                DataObject = new List<string> { categoryName }
            });
            Assert.That(ensureResponse.Ok, Is.True, "Failed to ensure category");

            var categoryData = await ensureResponse.JsonAsync<TempCategoryDTO>();
            if (categoryData == null)
            {
                Assert.Fail("JSON response from /api/manga/categories/ensure was null");
                return;
            }
            var categoryId = categoryData.CategoryId;

            // Wait for category to be available in public API (handle cache invalidation delay)
            // Optimize: Check more frequently (100ms) to reduce waiting time
            bool categoriesSynced = false;
            for (int i = 0; i < 50; i++)
            {
                var catsResp = await ApiRequest.GetAsync("/api/manga/categories");
                if (catsResp.Ok)
                {
                    var catsText = await catsResp.TextAsync();
                    if (catsText.Contains(categoryName))
                    {
                        categoriesSynced = true;
                        break;
                    }
                }
                await Task.Delay(100);
            }
            Assert.That(categoriesSynced, Is.True, "Category did not appear in /api/manga/categories list after creation");

            // Create Manga in that category
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var mangaInCat = new
            {
                Title = $"InCat_{uniqueId}",
                Path = "/app/cat/test",
                ThumbnailPath = "/app/thumb.jpg",
                categoryId
            };
            var mangaOutCat = new
            {
                title = $"OutCat_{uniqueId}",
                description = "Test Description",
                publicationDate = DateTime.UtcNow,
                status = "ongoing",
                // specific casing to verify API behavior
                categoryId = (int?)null
            };
            var resp1 = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaInCat });
            Assert.That(resp1.Ok, Is.True, $"Failed to create mangaInCat: {resp1.Status} {await resp1.TextAsync()}");

            var resp2 = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaOutCat });
            Assert.That(resp2.Ok, Is.True, $"Failed to create mangaOutCat: {resp2.Status} {await resp2.TextAsync()}");

            // Act: Navigate and Filter
            await Page.GotoAsync(BaseUrl + "/manga");
            // No need for Reload if we just navigated
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Open Category Autocomplete
            var categoryInput = Page.Locator(".manga-category-select input");
            await Expect(categoryInput).ToBeVisibleAsync();

            // Type the category name to search (tests search + selection)
            await categoryInput.FocusAsync();
            await categoryInput.ClearAsync();
            await categoryInput.PressSequentiallyAsync(categoryName);

            // The popover should appear automatically during typing.
            // If it doesn't, we'll try to click.
            var popover = Page.Locator(".mud-popover-open");
            if (await popover.CountAsync() == 0)
            {
                await categoryInput.ClickAsync(new() { Force = true });
            }

            // Wait for popover to appear explicitly
            await Expect(popover).ToBeVisibleAsync();

            // Select our category (it should be in the list)
            var option = popover.Locator(".mud-list-item").Filter(new() { HasText = categoryName }).First;

            // Wait for option to be visible
            await Expect(option).ToBeVisibleAsync();
            await option.ScrollIntoViewIfNeededAsync(); // Ensure it's in view
            await Page.WaitForTimeoutAsync(200); // Wait for animation
            await option.ClickAsync(); // Standard click without force

            // Wait for popover to close to ensure selection happened
            await Expect(popover).ToBeHiddenAsync();

            // Wait for filter application logic (URL update)
            await Page.WaitForTimeoutAsync(1000); // Allow time for debounce and URL update

            // URL check is fastest and verifies the trigger.
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]cat={categoryId}"));

            // Wait for grid to update
            var cardInCat = Page.Locator(".manga-card", new() { HasText = mangaInCat.Title });
            await Expect(cardInCat).ToBeVisibleAsync();

            // Assert
            // Use more specific wait for state
            await Expect(Page.Locator(".manga-card").Filter(new() { HasText = $"InCat_{uniqueId}" })).ToBeVisibleAsync();
            await Expect(Page.Locator(".manga-card").Filter(new() { HasText = $"OutCat_{uniqueId}" })).ToBeHiddenAsync();
        }

        [Test]
        public async Task CategoryFilter_SearchSyntax_ShouldWorkAsync()
        {
            // Arrange: Ensure Category exists
            var categoryName = $"Ctx{Guid.NewGuid():N}";
            var ensureResponse = await ApiRequest.PostAsync("/api/manga/categories/ensure", new()
            {
                DataObject = new List<string> { categoryName }
            });
            Assert.That(ensureResponse.Ok, Is.True, $"Ensure cat failed: {ensureResponse.Status}");
            var categoryData = await ensureResponse.JsonAsync<TempCategoryDTO>();
            if (categoryData == null)
            {
                Assert.Fail("JSON response from /api/manga/categories/ensure was null");
                return;
            }

            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var mangaTitle = $"SyntaxTest{uniqueId}";
            var manga = new
            {
                title = mangaTitle,
                categoryId = categoryData.CategoryId
            };
            var createResp = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = manga });
            Assert.That(createResp.Ok, Is.True, $"Create failed: {createResp.Status} {await createResp.TextAsync()}");

            // Act
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync($"category:{categoryName}");
            await Page.WaitForTimeoutAsync(1000); // Debounce

            // Assert
            await Expect(Page.Locator(".manga-card", new() { HasText = mangaTitle })).ToBeVisibleAsync();
        }

        private class TempCategoryDTO
        {
            [System.Text.Json.Serialization.JsonPropertyName("categoryId")]
            public int CategoryId { get; set; }
            [System.Text.Json.Serialization.JsonPropertyName("categoryName")]
            public string? CategoryName { get; set; }
        }
    }
}
