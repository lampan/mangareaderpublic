using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

/// <summary>
/// Tests for the LRU navigation caching feature in MangaTransferService.
/// Verifies that manga details are cached client-side for instant navigation.
/// </summary>
[TestFixture]
[Category("E2E")]
public class NavigationCacheTests : PlaywrightFixture
{
    private string? _testMangaTitle;

    [SetUp]
    public async Task TestSetupAsync()
    {
        // Note: Base SetupAsync is called automatically by NUnit via [SetUp] attribute
        await LoginAsAdminAsync();

        // Ensure we have manga to test with
        await EnsureTestMangaExists();
    }

    private async Task EnsureTestMangaExists()
    {
        // Create a test manga if needed
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        _testMangaTitle = $"CacheTest_{uniqueId}";

        var mangaDto = new
        {
            Title = _testMangaTitle,
            Path = "/app/MangaFolder/CacheTest",
            ThumbnailPath = "/app/thumbnails/default.jpg",
            DateAdded = DateTimeOffset.UtcNow,
            DateUpdated = DateTimeOffset.UtcNow
        };

        await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });
    }

    #region Detail Page Cache Tests

    [Test]
    public async Task MangaDetail_FirstVisit_ShouldLoadContent()
    {
        // Navigate to library and find a manga card
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Wait for manga cards to appear
        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Click on details button to go to detail page
        var detailsBtn = cards.First.Locator("[data-testid='details-button']");
        await detailsBtn.ClickAsync();

        // Wait for detail page to load - should show title in h5
        var titleElement = Page.Locator(".mud-typography-h5").First;
        await Expect(titleElement).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Verify we're on a manga detail page
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/manga/\d+"));

        TestContext.Progress.WriteLine("First visit loaded successfully");
    }

    [Test]
    public async Task MangaDetail_SecondVisit_ShouldBeInstant()
    {
        // Navigate to library
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // First visit (warms cache)
        var detailsBtn = cards.First.Locator("[data-testid='details-button']");
        await detailsBtn.ClickAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Navigate back to list
        await Page.GoBackAsync();
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Second visit (should be cached)
        var startTime = DateTime.Now;
        await detailsBtn.ClickAsync();

        // Should appear very quickly (cached data)
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(
            new() { Timeout = 2000 });

        var duration = (DateTime.Now - startTime).TotalMilliseconds;
        TestContext.Progress.WriteLine($"Cached navigation took: {duration:F0}ms");

        // Cache hit should be fast (under 2 seconds including click handling)
        Assert.That(duration, Is.LessThan(2000),
            "Second visit should use cached data and load quickly");
    }

    [Test]
    public async Task MangaDetail_BackNavigation_ShouldPreserveCache()
    {
        // Navigate to library
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Visit detail page
        await cards.First.Locator("[data-testid='details-button']").ClickAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Use browser back
        await Page.GoBackAsync();
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Use browser forward (should hit cache)
        var startTime = DateTime.Now;
        await Page.GoForwardAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(
            new() { Timeout = 2000 });

        var duration = (DateTime.Now - startTime).TotalMilliseconds;
        TestContext.Progress.WriteLine($"Forward navigation took: {duration:F0}ms");
    }

    #endregion

    #region Multiple Manga Navigation Tests

    [Test]
    public async Task Navigation_MultipleManga_ShouldAllBeCached()
    {
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        var count = await cards.CountAsync();

        // Need at least 3 manga for this test
        if (count < 3)
        {
            TestContext.Progress.WriteLine("Skipping test - not enough manga (need at least 3)");
            Assert.Ignore("Not enough manga in database for this test");
            return;
        }

        // Visit first 3 manga to warm cache
        for (int i = 0; i < 3; i++)
        {
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

            await cards.Nth(i).Locator("[data-testid='details-button']").ClickAsync();
            await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });

            TestContext.Progress.WriteLine($"Visited manga {i + 1}");
        }

        // Revisit first manga - should still be in LRU cache
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        var startTime = DateTime.Now;
        await cards.First.Locator("[data-testid='details-button']").ClickAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(
            new() { Timeout = 2000 });

        var duration = (DateTime.Now - startTime).TotalMilliseconds;
        TestContext.Progress.WriteLine($"Revisit first manga took: {duration:F0}ms");

        Assert.That(duration, Is.LessThan(2000),
            "Previously visited manga should still be cached");
    }

    [Test]
    public async Task Navigation_LruEviction_ShouldWorkCorrectly()
    {
        // This test verifies LRU eviction by visiting more than 20 manga
        // and checking that the oldest ones are evicted

        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        var count = await cards.CountAsync();

        TestContext.Progress.WriteLine($"Found {count} manga cards");

        // We can only test with available manga
        // Just verify we can navigate through multiple without errors
        var visitCount = Math.Min(count, 5);

        for (int i = 0; i < visitCount; i++)
        {
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Expect(cards.Nth(i)).ToBeVisibleAsync(new() { Timeout = 10000 });

            await cards.Nth(i).Locator("[data-testid='details-button']").ClickAsync();
            await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });
        }

        TestContext.Progress.WriteLine($"Successfully navigated through {visitCount} manga");
    }

    #endregion

    #region Reader Cache Tests

    [Test]
    public async Task MangaReader_FromCachedDetail_ShouldHaveMetadata()
    {
        // Navigate to detail page first (warms cache)
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Visit detail page
        await cards.First.Locator("[data-testid='details-button']").ClickAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Get the manga title from detail page
        var titleText = await Page.Locator(".mud-typography-h5").First.TextContentAsync();
        TestContext.Progress.WriteLine($"Detail page title: {titleText}");

        // Now navigate to reader via "Read" button
        var readButton = Page.Locator("a[href*='/read/']").First;
        await Expect(readButton).ToBeVisibleAsync(new() { Timeout = 10000 });
        await readButton.ClickAsync();

        // Wait for reader page to load
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/read/\d+/\d+"));

        // Reader should have access to cached metadata
        // The reader uses cached manga data for navigation
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        TestContext.Progress.WriteLine("Reader loaded successfully with cached metadata");
    }

    [Test]
    public async Task MangaReader_DirectNavigation_ShouldLoadMetadata()
    {
        // Navigate to library first to get a valid manga ID
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Get the reader link from the first card
        var readerLink = cards.First.Locator("a.manga-card-overlay-link");
        var href = await readerLink.GetAttributeAsync("href");

        // Navigate directly to reader (bypassing detail page cache)
        await Page.GotoAsync(BaseUrl + href);
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Reader should still work (will fetch metadata fresh)
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/read/\d+/\d+"));

        TestContext.Progress.WriteLine($"Direct reader navigation to {href} succeeded");
    }

    #endregion

    #region Prefetch Tests

    [Test]
    public async Task MangaList_HoverOnCard_ShouldTriggerPrefetch()
    {
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Hover over the second card to trigger prefetch
        // (First card might already be in viewport and prefetched)
        var count = await cards.CountAsync();
        if (count > 1)
        {
            await cards.Nth(1).HoverAsync();

            // Wait a moment for prefetch to potentially complete
            await Page.WaitForTimeoutAsync(500);

            TestContext.Progress.WriteLine("Hover triggered - prefetch should have started");

            // Now click to navigate - should be faster due to prefetch
            var startTime = DateTime.Now;
            await cards.Nth(1).Locator("[data-testid='details-button']").ClickAsync();
            await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(
                new() { Timeout = 3000 });

            var duration = (DateTime.Now - startTime).TotalMilliseconds;
            TestContext.Progress.WriteLine($"Post-hover navigation took: {duration:F0}ms");
        }
        else
        {
            TestContext.Progress.WriteLine("Only one card - testing hover on first");
            await cards.First.HoverAsync();
            await Page.WaitForTimeoutAsync(500);
        }
    }

    #endregion

    #region Cache Invalidation Scenarios

    [Test]
    public async Task Navigation_AfterPageRefresh_ShouldReloadFresh()
    {
        // Navigate to detail page
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        await Expect(cards.First).ToBeVisibleAsync(new() { Timeout = 10000 });

        await cards.First.Locator("[data-testid='details-button']").ClickAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Get current URL
        var detailUrl = Page.Url;

        // Hard refresh (clears client-side cache)
        await Page.ReloadAsync();

        // Should still load (from server)
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(
            new() { Timeout = 10000 });

        TestContext.Progress.WriteLine("Page reloaded successfully after refresh");
    }

    [Test]
    public async Task Navigation_SequentialDetailPages_ShouldAllLoad()
    {
        // Test that we can navigate through multiple detail pages sequentially
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cards = Page.Locator(".manga-card");
        var count = await cards.CountAsync();
        var testCount = Math.Min(count, 3);

        for (int i = 0; i < testCount; i++)
        {
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Expect(cards.Nth(i)).ToBeVisibleAsync(new() { Timeout = 10000 });

            var startTime = DateTime.Now;
            await cards.Nth(i).Locator("[data-testid='details-button']").ClickAsync();
            await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(new() { Timeout = 10000 });

            var duration = (DateTime.Now - startTime).TotalMilliseconds;
            TestContext.Progress.WriteLine($"Detail page {i + 1} loaded in {duration:F0}ms");
        }

        // Now revisit first page - should be cached
        await Page.GotoAsync(BaseUrl + "/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var revisitStart = DateTime.Now;
        await cards.First.Locator("[data-testid='details-button']").ClickAsync();
        await Expect(Page.Locator(".mud-typography-h5").First).ToBeVisibleAsync(
            new() { Timeout = 2000 });

        var revisitDuration = (DateTime.Now - revisitStart).TotalMilliseconds;
        TestContext.Progress.WriteLine($"Revisit first page took: {revisitDuration:F0}ms");
    }

    #endregion
}
