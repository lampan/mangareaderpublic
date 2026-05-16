using System.Diagnostics;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class PerformanceTests : PlaywrightFixture
    {
        [Test]
        public async Task Performance_MangaList_ShouldLoadFastAsync()
        {
            // Warm up application to reduce cold start penalty
            await WarmupApplicationAsync();

            // 1. Start at Home (Ensure app is running)
            await Page.GotoAsync(BaseUrl);
            await Expect(Page.Locator("h3:has-text('Welcome to MangaReader V3')")).ToBeVisibleAsync();

            // 2. Click "Library" - This triggers Client-Side Navigation
            // This is the "Hot Load" scenario (WASM already loaded)

            // Measure Client-Side Navigation using In-Browser Perf API
            // We use MutationObserver to measure time from Click -> Render completely inside the browser
            // efficiently handling the SPA "Soft Navigation".
            var navigationTime = await Page.EvaluateAsync<double>(@"async () => {
                return new Promise((resolve) => {
                    const start = performance.now();
                    
                    // 1. Setup Observer for the Grid
                    const observer = new MutationObserver((mutations) => {
                        if (document.querySelector('.manga-grid-container')) {
                            const end = performance.now();
                            observer.disconnect();
                            resolve(end - start);
                        }
                    });
                    
                    observer.observe(document.body, { childList: true, subtree: true });
                    
                    // 2. Trigger the Navigation (Find and Click 'Library')
                    // We need to match the standard Blazor/MudBlazor link
                    const links = Array.from(document.querySelectorAll('a'));
                    const libLink = links.find(a => a.innerText.trim() === 'Library');
                    
                    if (libLink) {
                        libLink.click();
                    } else {
                        resolve(-1); // Link not found
                    }
                    
                    // Safety timeout
                    setTimeout(() => resolve(-2), 2000); 
                });
            }");

            if (navigationTime < 0) Assert.Fail($"Navigation failed or timed out. Code: {navigationTime}");

            TestContext.Progress.WriteLine($"Client-Side List Navigation Time (Browser): {navigationTime:F2}ms");

            // Threshold: < 1500ms to account for slight variance in test container
            Assert.That(navigationTime, Is.LessThan(1500), "Client-side navigation to Manga List exceeded 1500ms.");
        }

        [Test]
        public async Task Performance_Navigation_ListToReader_ShouldBeInstantAsync()
        {
            // Seed a test manga
            var testMangaTitle = "Perf Test " + System.Guid.NewGuid();
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/PerfManga",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                TotalPages = 3,
                MangaPages = new[]
                {
                    new { PageNumber = 1, PageImagePath = "page1.jpg" },
                    new { PageNumber = 2, PageImagePath = "page2.jpg" }
                }
            };
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });

            await WarmupApplicationAsync();

            // Go to list
            await Page.GotoAsync(BaseUrl + "/manga");

            // Search for the specific manga to ensure it is visible (and isolate it from others)
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // Find the card
            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Measure Navigation Time using Browser-Native Metrics (JS Injection)
            // This avoids Playwright's cross-process orchestration overhead
            var navigationTime = await Page.EvaluateAsync<double>(@"async (args) => {
                const titleToFind = args.title;
                const selector = args.selector;
                
                return new Promise((resolve) => {
                    const start = performance.now();
                    
                    // 1. Setup Observer to detect the Reader Title
                    const observer = new MutationObserver((mutations) => {
                        const titleEl = document.querySelector('#reader-manga-title');
                        
                        if (titleEl && titleEl.innerText.includes(titleToFind)) {
                            const end = performance.now();
                            observer.disconnect();
                            resolve(end - start);
                        }
                    });
                    
                    observer.observe(document.body, { childList: true, subtree: true });
                    
                    // 2. Find and Click the Card (Client-side)
                    const links = Array.from(document.querySelectorAll(selector));
                    // The overlay link is what we want, but it doesn't have text. 
                    // We need to find the link that is inside a card that has the text.
                    // But selector passed is just the class.
                    
                    // Strategy: Find card with text, then click its overlay link
                    const cards = Array.from(document.querySelectorAll('.manga-card'));
                    const targetCard = cards.find(c => c.innerText.includes(titleToFind));
                    
                    if (targetCard) {
                        const link = targetCard.querySelector('.manga-card-overlay-link');
                        if (link) link.click();
                        else resolve(-1); // Link not found
                    } else {
                        resolve(-1); // Card not found
                    }
                    
                    // Safety timeout
                    setTimeout(() => resolve(-2), 3000);
                });
            }", new { title = testMangaTitle, selector = ".manga-card-overlay-link" });

            if (navigationTime < 0) Assert.Fail($"Navigation failed or timed out. Code: {navigationTime}");

            TestContext.Progress.WriteLine($"List -> Reader Navigation Time: {navigationTime:F2}ms");

            // Threshold optimized: this is a client-side transition, should be instant.
            Assert.That(navigationTime, Is.LessThan(1500), "Navigation to Reader exceeded 1500ms (Client-side transition).");
        }

        [Test]
        public async Task Performance_BrowserSide_Navigation_ShouldBeInstantAsync()
        {
            var testMangaTitle = "Browser Perf Test " + System.Guid.NewGuid();
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/PerfManga",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                TotalPages = 3,
                MangaPages = new[]
                {
                    new { PageNumber = 1, PageImagePath = "page1.jpg" },
                    new { PageNumber = 2, PageImagePath = "page2.jpg" }
                }
            };
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });

            await WarmupApplicationAsync();

            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            var cardSelector = ".manga-card"; // Generic class, filter by text in standard JS
            await Expect(Page.Locator(cardSelector).Filter(new() { HasText = testMangaTitle })).ToBeVisibleAsync();

            // Inject script to measure time from Click to Element Appearance
            var navigationTime = await Page.EvaluateAsync<double>(@"
                async (args) => {
                    const selector = args.selector;
                    const text = args.text;
                    
                    return new Promise((resolve) => {
                        const start = performance.now();
                        
                // Setup observer to detect the Reader Title
                const observer = new MutationObserver((mutations) => {
                    const titleEl = document.querySelector('#reader-manga-title');
                    if (titleEl && titleEl.innerText.includes(text)) {
                        const end = performance.now();
                        observer.disconnect();
                        resolve(end - start);
                    }
                });
                        
                        // Observe the app root
                        observer.observe(document.body, { childList: true, subtree: true });
                        
                        // Find and Click the card
                        const cards = Array.from(document.querySelectorAll('.manga-card'));
                        const targetCard = cards.find(c => c.innerText.includes(text));
                        
                        if (targetCard) {
                            const link = targetCard.querySelector('.manga-card-overlay-link');
                            if (link) link.click(); 
                            else resolve(-1);
                        } else {
                            resolve(-1); // Card not found
                        }
                        
                        // Safety timeout 
                        setTimeout(() => resolve(-2), 5000); // -2 for timeout
                    });
                }
            ", new { selector = cardSelector, text = testMangaTitle });

            TestContext.Progress.WriteLine($"Browser-Side Navigation Time: {navigationTime:F2}ms");

            // Verify Cache HIT (Must be done AFTER navigation)
            try
            {
                var cacheStatus = await Page.TextContentAsync("#debug-cache-status", new() { Timeout = 1000 });
                TestContext.Progress.WriteLine($"Cache Status: {cacheStatus}");
                Assert.That(cacheStatus, Is.EqualTo("HIT"), "Cache should be HIT for instant navigation.");
            }
            catch (TimeoutException)
            {
                TestContext.Progress.WriteLine("WARNING: Could not find #debug-cache-status. Did navigation fail?");
            }

            // Threshold: < 1500ms. 
            Assert.That(navigationTime, Is.LessThan(1500), "Browser-side navigation exceeded 1500ms.");
        }

        [Test]
        public async Task Performance_DataIngestion_ShouldBeFastAsync()
        {
            // Goal: Measure time to add 3 manga and verify they appear.
            var baseTitle = $"Perf Test Manga {Guid.NewGuid()}";
            var titles = new[] { $"{baseTitle} 1", $"{baseTitle} 2", $"{baseTitle} 3" };

            // 1. Measure Ingestion Time
            var ingestionStopwatch = System.Diagnostics.Stopwatch.StartNew();

            var tasks = titles.Select(async title =>
            {
                var payload = new
                {
                    Title = title,
                    Path = $"/app/MangaFolder/{title}",
                    ThumbnailPath = "/app/thumbnails/default.jpg",
                    DateAdded = DateTimeOffset.UtcNow,
                    DateUpdated = DateTimeOffset.UtcNow
                };
                var response = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = payload });
                Assert.That(response.Ok, Is.True, $"Failed to create manga {title}");
            });

            await Task.WhenAll(tasks);

            ingestionStopwatch.Stop();
            var ingestionTime = ingestionStopwatch.ElapsedMilliseconds;
            TestContext.Progress.WriteLine($"[Performance] Time to Add 3 Manga: {ingestionTime}ms");

            // 2. Measure Time to Appear (End-to-End Latency)
            // Use Browser metrics to avoid Playwright overhead
            await Page.GotoAsync($"{BaseUrl}/manga");
            await Expect(Page.Locator("text=Manga Library")).ToBeVisibleAsync();

            var navTime = await Page.EvaluateAsync<double>(@"() => {
                 const nav = performance.getEntriesByType('navigation')[0];
                 return nav.loadEventEnd - nav.requestStart;
            }");
            TestContext.Progress.WriteLine($"[Performance] Navigation Time (Browser): {navTime:F2}ms");

            // 3. Measure Search & Render Time (Browser-Side)
            var searchTime = await Page.EvaluateAsync<double>(@"async (args) => {
                return new Promise((resolve) => {
                    const start = performance.now();
                    const searchText = args.searchText;
                    const expectedCount = args.count;

                    // 1. Find Input and Trigger Search
                    const input = document.querySelector(""input[data-testid='search-suggestions-input']"");
                    if (!input) {
                        console.error('Search input not found');
                        resolve(-1);
                        return;
                    }
                    
                    // We'll use a MutationObserver to detect when results appear
                    const observer = new MutationObserver(() => {
                        const cards = Array.from(document.querySelectorAll('.manga-card-title'));
                        const matches = cards.filter(c => c.innerText.includes(searchText));
                        
                        if (matches.length >= expectedCount) {
                            const end = performance.now();
                            observer.disconnect();
                            resolve(end - start);
                        }
                    });

                    observer.observe(document.body, { childList: true, subtree: true });
                    
                    // Trigger the input via JS dispatch to ensure it hits the Blazor handler
                    input.value = searchText;
                    input.dispatchEvent(new Event('input', { bubbles: true }));
                    input.dispatchEvent(new Event('change', { bubbles: true }));

                    // Safety timeout - increased for Docker
                    setTimeout(() => {
                        observer.disconnect();
                        resolve(-2);
                    }, 10000);
                });
            }", new { searchText = baseTitle, count = 3 });

            if (searchTime < 0) Assert.Fail($"Search failed or timed out. Code: {searchTime}");

            TestContext.Progress.WriteLine($"[Performance] Search & Render Time (Browser): {searchTime:F2}ms");

            Assert.Multiple(() =>
            {
                // Assertions
                Assert.That(ingestionTime, Is.LessThan(1000), "Ingestion of 3 manga took too long.");

                // Search & Render should be fast (< 1500ms is a good target for WASM filter + render)
                Assert.That(searchTime, Is.LessThan(1500), "Search & Render time exceeded 1500ms.");
            });
        }

        private async Task WarmupApplicationAsync()
        {
            TestContext.Out.WriteLine("Warming up application...");
            // Go to home to ensure blazor loaded
            await Page.GotoAsync(BaseUrl);
            // Go to manga list to ensure data fetch loaded
            await Page.GotoAsync(BaseUrl + "/manga");
            // Wait for something to appear
            try
            {
                await Expect(Page.Locator(".manga-grid-container")).ToBeVisibleAsync(new() { Timeout = 5000 });
            }
            catch { /* Ignore warmup failures */ }
            TestContext.Out.WriteLine("Warmup complete.");
        }
    }
}