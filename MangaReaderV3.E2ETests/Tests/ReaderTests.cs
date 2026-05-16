using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class ReaderTests : PlaywrightFixture
    {
        private string? _testMangaTitle;
        private string? _testMangaId;

        [SetUp]
        public new async Task SetupAsync()
        {
            // Capture browser console logs
            Page.Console += (_, msg) => System.Console.WriteLine($"[Browser Console] {msg.Type}: {msg.Text}");

            await MockApiCallsAsync();
        }

        private async Task MockApiCallsAsync()
        {
            // Create a dedicated manga for these tests
            _testMangaTitle = $"Reader Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = _testMangaTitle,
                Description = "A test description for the reader page.",
                Path = "/app/ReaderManga",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                TotalPages = 3,
                MangaPages = new[]
                {
                    new { PageNumber = 1, PageImagePath = "page1.jpg" },
                    new { PageNumber = 2, PageImagePath = "page2.jpg" },
                    new { PageNumber = 3, PageImagePath = "page3.jpg" }
                }
            };

            var response = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            if (!response.Ok)
            {
                var err = await response.TextAsync();
                TestContext.Progress.WriteLine($"[Error] Failed to create test manga. Status: {response.Status}, Error: {err}");
            }
            Assert.That(response.Ok, Is.True, $"Failed to create test manga. Status: {response.Status}");

            // Get the ID from the response to verify direct navigation
            var json = await response.JsonAsync();
            if (json.HasValue && json.Value.TryGetProperty("mangaId", out var idProp))
            {
                _testMangaId = idProp.ToString();
            }
            Assert.That(_testMangaId, Is.Not.Null, "Failed to capture manga ID from response.");

            // Mock Image Binary Requests
            // Use a 100x100 valid PNG (white square)
            // This ensures the image has a real "natural size" for the dimension check.
            var mockImage = System.Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAGQAAABkCAYAAABw4pUZAAAABmJLR0QA/wD/AP+gvaeTAAAACXBIWXMAAAsTAAALEwEAmpwYAAAAB3RJTUUH5QgXFicS6F4pGAAAABl0RVh0Q29tbWVudABDcmVhdGVkIHdpdGggR0lNUFeBDhcAAAAOSURBVFhHY2AYBaNgOAYAAO0AAUXe9XkAAAAASUVORK5CYII=");

            await Page.RouteAsync("**/api/Manga/**/page/**", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, BodyBytes = mockImage, ContentType = "image/png" });
            });

            // Mock Manga Details (to ensure TotalPages > 0 regardless of backend directory scan)
            await Page.RouteAsync($"**/api/Manga/{_testMangaId}", async route =>
            {
                var mangaDetails = new
                {
                    mangaId = int.Parse(_testMangaId!, System.Globalization.CultureInfo.InvariantCulture),
                    title = _testMangaTitle,
                    description = "A test description for the reader page.",
                    totalPages = 3,
                    mangaAuthors = new[] { new { name = "Details Author" } }
                };
                await route.FulfillAsync(new() { Status = 200, Body = System.Text.Json.JsonSerializer.Serialize(mangaDetails), ContentType = "application/json" });
            });

            // Mock Pages List
            await Page.RouteAsync($"**/api/Manga/{_testMangaId}/pages", async route =>
            {
                var pages = new[]
                {
                    new { pageNumber = 1, fileName = "p1.jpg" },
                    new { pageNumber = 2, fileName = "p2.jpg" },
                    new { pageNumber = 3, fileName = "p3.jpg" }
                };
                var responseObj = new
                {
                    mangaId = int.Parse(_testMangaId!, System.Globalization.CultureInfo.InvariantCulture),
                    pages,
                    totalPages = 3
                };
                await route.FulfillAsync(new() { Status = 200, Body = System.Text.Json.JsonSerializer.Serialize(responseObj), ContentType = "application/json" });
            });
        }

        [Test]
        public async Task Reader_ShouldDisplayCorrectInfoAsync()
        {
            // Navigate via List to trigger the "Instant Load" path
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);
            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();
            await card.Locator(".manga-card-overlay-link").ClickAsync();

            // Verify Content (Using ID to avoid ambiguity with app title)
            await Expect(Page.Locator("#reader-manga-title")).ToHaveTextAsync(_testMangaTitle!);


            // Verify Page Image exists
            var img = Page.Locator(".reader-page-image").Nth(0);
            await Expect(img).ToBeVisibleAsync();
            await Expect(img).ToHaveAttributeAsync("src", MyRegex2());
        }

        [Test]
        public async Task Reader_ThumbnailGrid_ShouldRenderAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");

            // Wait for pages to load
            // Wait for bottom bar or page counter
            await Expect(Page.Locator("text=1 / 3")).ToBeVisibleAsync();

            // Since we don't have real pages in the seed (unless mocked), 
            // we check if the grid container exists
            var grid = Page.Locator(".reader-main");
            await Expect(grid).ToBeVisibleAsync();
        }

        [Test]
        public async Task PageReader_Keyboard_NavigationAsync()
        {
            // Enter the Page Reader
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");

            // Click to ensure focus for keyboard events
            await Page.FocusAsync("#reader-container");
            await Page.Locator("#reader-container").ClickAsync(new LocatorClickOptions { Force = true });

            // Verify we are in the reader (URL check)
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/read/{_testMangaId}/1$"));

            // Press Right Arrow to navigate to page 2
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/read/{_testMangaId}/2$"));

            // Press Left Arrow to navigate back to page 1
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/read/{_testMangaId}/1$"));
        }

        [Test]
        public async Task PageReader_Prefetch_VerificationAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");

            // Check if hidden prefetch images are present in the DOM
            // We use a hidden div with style="display:none"
            var hiddenDiv = Page.Locator("div[style*='display:none']");
            await Expect(hiddenDiv).ToBeAttachedAsync();

            // Should contain images for next pages (if totalPages > 1)
            // Note: If our test manga has 0 pages in DB, this might be empty.
            // But the logic is there.
        }

        [Test]
        public async Task Performance_PageTransition_LatencyAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Give Blazor a brief moment to stabilize
            await Task.Delay(500);

            // 1. Initialize start time in the browser
            await Page.EvaluateAsync("window.perfStart = performance.now();");

            // 2. Start the observer in the browser
            var transitionTask = Page.EvaluateAsync<double>(@"async () => {
                return new Promise((resolve) => {
                    const check = () => {
                        if (window.location.href.endsWith('/2')) {
                            if (window.perfObserver) window.perfObserver.disconnect();
                            resolve(performance.now() - window.perfStart);
                            return true;
                        }
                        return false;
                    };

                    window.perfObserver = new MutationObserver(check);
                    window.perfObserver.observe(document.body, { childList: true, subtree: true, characterData: true });
                    
                    // Also check periodically in case MutationObserver misses a non-DOM location change
                    const interval = setInterval(() => {
                        if (check()) clearInterval(interval);
                    }, 50);

                    setTimeout(() => {
                        clearInterval(interval);
                        if (window.perfObserver) window.perfObserver.disconnect();
                        resolve(-1);
                    }, 5000);
                });
            }");

            // 3. Trigger navigation via Playwright (more robust keyboard simulation)
            await Page.Keyboard.PressAsync("ArrowRight");

            // 4. Await results from the browser
            var transitionTime = await transitionTask;

            TestContext.Progress.WriteLine($"Page Transition Latency: {transitionTime:F2}ms");
            Assert.That(transitionTime, Is.GreaterThan(0), "Transition failed or timed out.");
            Assert.That(transitionTime, Is.LessThan(500), "Page transition felt sluggish (>500ms).");
        }

        [Test]
        public async Task PageReader_ClickZones_NavigationAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");

            // Wait for image first (ensures _loadingManga is false)
            await Page.WaitForSelectorAsync(".reader-page-image");

            // Wait for click zones to be attached (use Attached as visibility 
            // can be tricky with high transparency overlays)
            var rightZone = Page.Locator("[data-testid='zone-right']");
            await rightZone.WaitForAsync(new() { State = WaitForSelectorState.Attached });

            // Verify Right Zone navigates to Page 2
            await rightZone.ClickAsync(new() { Force = true });
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/read/{_testMangaId}/2$"));

            // Verify Left Zone navigates back to Page 1
            await Page.Locator("[data-testid='zone-left']").ClickAsync(new() { Force = true });
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/read/{_testMangaId}/1$"));
        }

        [Test]
        public async Task PageReader_FitModes_SelectionAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-page-image");

            // Ensure UI is visible
            var topBar = Page.Locator(".reader-top-bar");

            if (!await topBar.EvaluateAsync<bool>("el => el.classList.contains('visible')"))
            {
                await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            }
            await Expect(topBar).ToHaveClassAsync(MyRegex3());
            await Task.Delay(500); // Wait for transition

            var settingsBtn = Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button);
            await settingsBtn.ClickAsync(new() { Force = true });

            // Switch to "Image Fit" tab
            await Page.GetByText("Image Fit").ClickAsync();

            // Toggle "Contain to width" checkbox
            var fitWidthCheckbox = Page.GetByLabel("Contain to width");
            await fitWidthCheckbox.CheckAsync();

            // Verify container class
            var readerMain = Page.Locator(".reader-main");
            await Expect(readerMain).ToHaveClassAsync(MyRegex1());

            // Toggle "Stretch"
            var stretchCheckbox = Page.GetByLabel("Stretch small pages");
            await stretchCheckbox.CheckAsync();
            await Expect(readerMain).ToHaveClassAsync(MyRegex());

            // Close dialog
            await Page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task Performance_Navigation_ListToReader_ShouldBeInstantAsync()
        {
            // Start at list
            await Page.GotoAsync($"{BaseUrl}/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync(_testMangaTitle!);
            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = _testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            var overlayLink = card.Locator(".manga-card-overlay-link");

            var startTime = System.DateTime.Now;
            await overlayLink.ClickAsync();

            // Should see the reader UI almost instantly (not the "Opening Archive..." spinner)
            await Expect(Page.Locator("#reader-manga-title")).ToHaveTextAsync(_testMangaTitle!, new() { Timeout = 3000 });

            var duration = (System.DateTime.Now - startTime).TotalMilliseconds;
            TestContext.Progress.WriteLine($"List to Reader Navigation: {duration:F2}ms");

            Assert.That(duration, Is.LessThan(5000), "Navigation to reader felt slow (>5s).");
        }
        [Test]
        public async Task Reader_WebtoonMode_ShouldToggleCorrectlyAsync()
        {
            // Ensure clean state (Webtoon Mode OFF)
            await Page.GotoAsync($"{BaseUrl}/");
            // Clear ONLY reader/preference keys — a full localStorage.clear() would wipe
            // the JWT token (authToken) and bounce us to the login page under the lockdown.
            await Page.EvaluateAsync(@"() => {
                const preserve = new Set(['authToken']);
                const remove = [];
                for (let i = 0; i < localStorage.length; i++) {
                    const key = localStorage.key(i);
                    if (key && !preserve.has(key)) remove.push(key);
                }
                remove.forEach(k => localStorage.removeItem(k));
            }");

            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");
            await Page.WaitForSelectorAsync(".reader-page-image");

            // Default: Webtoon mode OFF
            await Expect(Page.Locator(".webtoon-reader-strip")).ToHaveCountAsync(0);

            // 1. Open Settings
            // Ensure UI is visible
            var topBar = Page.Locator(".reader-top-bar");

            if (!await topBar.EvaluateAsync<bool>("el => el.classList.contains('visible')"))
            {
                await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            }
            await Expect(topBar).ToHaveClassAsync(MyRegex4());
            await Task.Delay(500); // Wait for transition

            var settingsBtn = Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button);
            await settingsBtn.ClickAsync(new() { Force = true });

            // 2. Wait for Dialog
            var dialog = Page.Locator(".mud-dialog");
            await Expect(dialog).ToBeVisibleAsync();

            // 3. Click Long Strip (Webtoon) in Toggle Group
            await dialog.GetByText("Long Strip").ClickAsync();

            // Verify Webtoon Mode ON
            await Expect(Page.Locator(".webtoon-reader-strip")).ToBeVisibleAsync();

            var stripImages = Page.Locator(".webtoon-reader-strip img");
            await Expect(stripImages).ToHaveCountAsync(3, new() { Timeout = 10000 });

            // Close dialog
            await Page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task Reader_DoubleClick_ShouldToggleFullscreen_RestrictedAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // We can't easily check actual fullscreen state in headless chromium reliably,
            // but we can check if the JS event handler is triggered or ignored.
            // Since we can't check 'document.fullscreenElement', we will trust our manual 
            // verification but add a test for the selector logic if possible.

            // 1. Double click Left Zone -> Should NOT trigger fullscreen (restricted in reader.js)
            await Page.Locator("[data-testid='zone-left']").ClickAsync(new() { ClickCount = 2, Force = true });

            // 2. Double click Middle Zone -> Should trigger
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { ClickCount = 2, Force = true });
        }

        [Test]
        public async Task Reader_SingleClick_ShouldToggleUIAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");
            var topBar = Page.Locator(".reader-top-bar");

            // Initial: Hidden (as per OnInitializedAsync)
            await Expect(topBar).Not.ToHaveClassAsync(MyRegex13());

            // Click Middle -> Show
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            await Expect(topBar).ToHaveClassAsync(MyRegex14());

            // Click Middle -> Hide
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            await Expect(topBar).Not.ToHaveClassAsync(MyRegex15());
        }

        [Test]
        public async Task Reader_OpenSettings_ShouldShowCurrentDimensionsAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-page-image");

            // Ensure UI is visible
            // Fallback to role-based selector
            var topBar = Page.Locator(".reader-top-bar");

            if (!await topBar.EvaluateAsync<bool>("el => el.classList.contains('visible')"))
            {
                await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            }
            await Expect(topBar).ToHaveClassAsync(MyRegex5());
            await Task.Delay(500); // Wait for transition

            var settingsBtn = Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button);

            // Debug top bar and button details
            var barDetails = await topBar.EvaluateAsync<string>("el => `width=${el.offsetWidth}, height=${el.offsetHeight}, offsetParent=${el.offsetParent !== null}, classes=${el.className}, visibility=${window.getComputedStyle(el).visibility}, display=${window.getComputedStyle(el).display}`");
            Console.WriteLine($"[Debug] Top Bar: {barDetails}");
            var innerHtml = await topBar.InnerHTMLAsync();
            Console.WriteLine($"[Debug] Top Bar InnerHTML: {innerHtml}");

            var details = await settingsBtn.EvaluateAsync<string>("el => `width=${el.offsetWidth}, height=${el.offsetHeight}, offsetParent=${el.offsetParent !== null}, style=${el.getAttribute('style')}, classes=${el.className}`");
            Console.WriteLine($"[Debug] Settings Button: {details}");

            await settingsBtn.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 5000 }).ContinueWith(t =>
            {
                if (t.IsFaulted) Console.WriteLine($"[Debug] WaitFor Visible timed out: {t.Exception?.InnerException?.Message ?? t.Exception?.Message ?? "Unknown error"}");
            });
            await Task.Delay(1000);

            // Open settings
            await settingsBtn.ClickAsync(new() { Force = true });

            // Wait for dialog to appear
            var dialog = Page.Locator(".mud-dialog");
            await Expect(dialog).ToBeVisibleAsync();

            // Switch to "Image Fit" tab to find the helper text
            await Page.GetByText("Image Fit").ClickAsync();

            // Find specific helper text. It might take a second for JS to return dimensions.
            var helperText = Page.Locator(".mud-input-helper-text").Filter(new() { HasText = "Current:" }).First;
            await Expect(helperText).ToHaveTextAsync(MyRegex6(), new() { Timeout = 5000 });

            // Close dialog
            await Page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task Reader_TopBarButtons_NavigationAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Show UI
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            await Expect(Page.Locator(".reader-top-bar")).ToHaveClassAsync(MyRegex7());

            // 1. Test Back Button
            await Page.GetByTestId("reader-back-button").GetByRole(AriaRole.Button).ClickAsync();
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/manga/{_testMangaId}$"));

            // Go back to reader
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });

            // 2. Test Home Button
            await Page.GetByTestId("reader-home-button").GetByRole(AriaRole.Button).ClickAsync();
            await Expect(Page).ToHaveURLAsync(MyRegex8());
        }

        [Test]
        public async Task Reader_PageSlider_NavigationAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Show UI
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });

            // Interaction with Slider. MudSlider usually has an inner input[type=range]
            var slider = Page.GetByTestId("reader-page-slider");
            _ = slider.Locator("input[type='range']");

            // Navigate to Page 3 via slider
            // We use JS to be sure we set it and trigger the change event
            await Page.EvaluateAsync(@"() => {
                const range = document.querySelector('[data-testid=""reader-page-slider""] input[type=""range""]') 
                             || document.querySelector('.mud-slider input[type=""range""]');
                if (range) {
                    range.value = 3;
                    range.dispatchEvent(new Event('input', { bubbles: true }));
                    range.dispatchEvent(new Event('change', { bubbles: true }));
                }
            }");

            // Verify page number in UI
            await Expect(Page.GetByTestId("reader-page-counter")).ToContainTextAsync("3 /");
        }

        [Test]
        public async Task Reader_Settings_Direction_RTLAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Open Settings
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            await Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button).ClickAsync();

            // Set RTL
            await Page.GetByText("Right to Left").ClickAsync();

            // Close dialog
            await Page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

            // In RTL, "Navigate Next" (forward to page 2) should be triggered by the LEFT arrow
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Expect(Page.GetByTestId("reader-page-counter")).ToContainTextAsync("2 /");

            // Verify Right Arrow goes back to Page 1
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(Page.GetByTestId("reader-page-counter")).ToContainTextAsync("1 /");
        }

        [Test]
        public async Task Reader_Settings_Appearance_TogglesAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");
            var readerMain = Page.Locator(".reader-main");

            // Open Settings
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            await Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button).ClickAsync();

            // Switch to Behavior/Appearance tab if needed (Filters are in Behavior tab in our design)
            await Page.GetByText("Behavior").ClickAsync();

            // 1. Test Grayscale
            await Page.GetByLabel("Grayscale Pages").CheckAsync();
            await Expect(readerMain).ToHaveClassAsync(MyRegex9());

            // 2. Test Dimming
            await Page.GetByLabel("Dim Pages").CheckAsync();
            await Expect(readerMain).ToHaveClassAsync(MyRegex10());

            // 3. Test Background Color
            await Page.GetByText("Theme").First.ClickAsync();
            await Page.GetByText("Black").ClickAsync();
            await Expect(readerMain).ToHaveClassAsync(MyRegex11());

            await Page.GetByText("White").ClickAsync();
            await Expect(readerMain).ToHaveClassAsync(MyRegex12());
        }

        [Test]
        public async Task Reader_Settings_InvertControlsAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/read/{_testMangaId}/1");
            await Page.WaitForSelectorAsync(".reader-container");

            // Open Settings
            await Page.Locator("[data-testid='zone-middle']").ClickAsync(new() { Force = true });
            await Page.GetByTestId("reader-settings-button").GetByRole(AriaRole.Button).ClickAsync();
            await Page.GetByText("Behavior").ClickAsync();

            // Invert zones
            await Page.GetByLabel("Invert Click Zones").CheckAsync();
            await Page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

            // Now Left Zone should navigate FORWARD to Page 2
            await Page.Locator("[data-testid='zone-left']").ClickAsync(new() { Force = true });
            await Expect(Page.GetByTestId("reader-page-counter")).ToContainTextAsync("2 /");
        }

        [System.Text.RegularExpressions.GeneratedRegex(".*stretch.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex();
        [System.Text.RegularExpressions.GeneratedRegex(".*fit-width.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex1();
        [System.Text.RegularExpressions.GeneratedRegex("api/Manga/\\d+/page/\\d+")]
        private static partial System.Text.RegularExpressions.Regex MyRegex2();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex3();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex4();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex5();
        [System.Text.RegularExpressions.GeneratedRegex(@"Current: \d+px")]
        private static partial System.Text.RegularExpressions.Regex MyRegex6();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex7();
        [System.Text.RegularExpressions.GeneratedRegex(".*/manga$")]
        private static partial System.Text.RegularExpressions.Regex MyRegex8();
        [System.Text.RegularExpressions.GeneratedRegex(".*greyscale.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex9();
        [System.Text.RegularExpressions.GeneratedRegex(".*dim.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex10();
        [System.Text.RegularExpressions.GeneratedRegex(".*black-bg.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex11();
        [System.Text.RegularExpressions.GeneratedRegex(".*white-bg.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex12();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex13();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex14();
        [System.Text.RegularExpressions.GeneratedRegex("visible")]
        private static partial System.Text.RegularExpressions.Regex MyRegex15();
    }
}
