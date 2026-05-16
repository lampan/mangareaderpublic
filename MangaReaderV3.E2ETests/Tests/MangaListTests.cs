using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class MangaListTests : PlaywrightFixture
    {
        [Test]
        public async Task HomePage_Should_LoadAsync()
        {
            await Page.GotoAsync(BaseUrl);
            await Expect(Page).ToHaveTitleAsync(MyRegex1());

        }

        [Test]
        public async Task NavigateToLibrary_ShouldShowMangaGridAsync()
        {
            // Arrange
            // Ensure we are at the home page first (optional, but good for stability)
            await Page.GotoAsync(BaseUrl);

            // Act
            // Click the "Library" link in the navigation
            await Page.ClickAsync("text=Library");

            // Assert
            // Wait for URL to contain /manga
            await Expect(Page).ToHaveURLAsync(MyRegex());

            // Validate the title or header
            // Use a selector that targets the page header "Manga Library"
            var header = Page.Locator("h3:has-text('Manga Library')");
            await Expect(header).ToBeVisibleAsync();

            // Verify the grid container is present
            var gridContainer = Page.Locator(".manga-grid-container");
            await Expect(gridContainer).ToBeVisibleAsync();
        }

        [Test]
        public async Task VerifyBackendIntegration_CreateAndListMangaAsync()
        {
            // Arrange: Create a manga via API
            var testMangaTitle = $"Integration Test Manga {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder/TestManga", // Dummy path
                ThumbnailPath = "/app/thumbnails/default.jpg", // Dummy path
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow
            };

            var response = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });

            // Log status for debugging
            Assert.That(response.Ok, Is.True, $"Failed to create test manga via API: {response.StatusText}");

            // Act: Navigate to Library
            await Page.GotoAsync(BaseUrl);
            await Page.ClickAsync("text=Library");

            // Assert: Verify new manga is in the list
            await Expect(Page).ToHaveURLAsync(MyRegex2());

            // Search to find the specific manga (handles pagination)
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // Wait for loading to complete and find the manga card with the title
            var mangaCard = Page.Locator(".manga-card", new PageLocatorOptions { HasText = testMangaTitle });
            await Expect(mangaCard).ToBeVisibleAsync();


        }

        [Test]
        public async Task MangaListLayout_ShouldHaveAllComponentsAsync()
        {
            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");

            // Verify page header
            var header = Page.Locator("h3:has-text('Manga Library')");
            await Expect(header).ToBeVisibleAsync();

            // Verify grid container exists
            var gridContainer = Page.Locator(".manga-grid-container");
            await Expect(gridContainer).ToBeVisibleAsync();

            // Verify header section with search bar is present
            var headerSection = Page.Locator(".manga-grid-header");
            await Expect(headerSection).ToBeVisibleAsync();

            // Verify search bar is present and centered (within header)
            var searchBar = Page.Locator(".manga-grid-search");
            await Expect(searchBar).ToBeVisibleAsync();

            // Verify search input is within the search container
            var searchInput = searchBar.GetByPlaceholder("Search manga...");
            await Expect(searchInput).ToBeVisibleAsync();

            // Verify manga count text is present
            var mangaCount = Page.Locator(".manga-count");
            await Expect(mangaCount).ToBeVisibleAsync();


        }

        [Test]
        public async Task MangaListLayout_SearchBarShouldBeCenteredAsync()
        {
            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");

            // Get the header section and search bar
            var headerSection = Page.Locator(".manga-grid-header");
            var searchBar = Page.Locator(".manga-grid-search");

            await Expect(headerSection).ToBeVisibleAsync();
            await Expect(searchBar).ToBeVisibleAsync();

            // Verify search bar is a child of the header (proper structure)
            var searchInHeader = headerSection.Locator(".manga-grid-search");
            await Expect(searchInHeader).ToBeVisibleAsync();


        }

        [Test]
        public async Task MangaListLayout_PaginationAppearsWithMultiplePagesAsync()
        {
            // Seed enough manga to trigger pagination (more than page size)
            for (int i = 0; i < 30; i++)
            {
                var mangaDto = new
                {
                    Title = $"Pagination Test Manga {i} {System.Guid.NewGuid()}",
                    Path = "/app/MangaFolder/TestManga",
                    ThumbnailPath = "/app/thumbnails/default.jpg",
                    DateAdded = System.DateTimeOffset.UtcNow,
                    DateUpdated = System.DateTimeOffset.UtcNow
                };
                await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            }

            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");

            // Wait for content to load
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Verify pagination appears (should have at least one pagination element)
            var paginationElements = Page.Locator(".manga-grid-pagination");

            // Should have 2 pagination elements (top and bottom) when there are multiple pages
            // Use ToHaveCountAsync to wait for the elements to appear (handles loading delay)
            await Expect(paginationElements).ToHaveCountAsync(2);

            var count = await paginationElements.CountAsync();
        }

        [Test]
        public async Task MangaListLayout_EmptyStateShowsWhenNoResultsAsync()
        {
            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for something that won't exist (use unique random string)
            var searchInput = Page.GetByPlaceholder("Search manga...");
            var uniqueSearch = $"NoSuchManga_{System.Guid.NewGuid():N}";
            await searchInput.FillAsync(uniqueSearch);

            // Wait for URL to update (confirms search triggered)
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q={uniqueSearch}"), new() { Timeout = 5000 });

            // Wait for the search to complete and empty state to appear
            var emptyState = Page.Locator(".manga-grid-empty");
            await Expect(emptyState).ToBeVisibleAsync(new() { Timeout = 10000 });

            // Verify empty state has the expected message
            var noMangaText = emptyState.Locator("text=No manga found");
            await Expect(noMangaText).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaGridLayout_CardsUseCorrectStructureAsync()
        {
            // Create a manga for testing
            var testMangaTitle = $"Layout Structure Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder/TestManga",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow
            };
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });

            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");

            // Search for our test manga
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // Find the manga card
            var card = Page.Locator(".manga-card", new PageLocatorOptions { HasText = testMangaTitle });
            await Expect(card).ToBeVisibleAsync();

            // Verify card structure
            var thumbnail = card.Locator(".manga-card-thumbnail");
            await Expect(thumbnail).ToBeVisibleAsync();

            // Bottom overlay with title should always be visible
            var bottomOverlay = card.Locator(".manga-card-overlay-bottom");
            await Expect(bottomOverlay).ToBeVisibleAsync();

            var title = card.Locator(".manga-card-title");
            await Expect(title).ToBeVisibleAsync();
            await Expect(title).ToHaveTextAsync(testMangaTitle);
        }

        [Test]
        public async Task MangaCard_ShouldShowFavoriteIndicator_ForAuthenticatedUsersAsync()
        {
            // 1. Arrange: Login
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl!.Replace(":80", "") + "/?$"));

            // 2. Create a test manga
            var testMangaTitle = $"Favorite Indicator Test {System.Guid.NewGuid()}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder/TestManga",
                ThumbnailPath = "/app/thumbnails/default.jpg"
            };
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaDto });

            // 3. Act: Navigate to Library
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.GetByPlaceholder("Search manga...").FillAsync(testMangaTitle);

            // 4. Assert: Verify heart icon is visible
            // Non-favorited manga should show favorite button
            var card = Page.Locator(".manga-card").Filter(new() { HasText = testMangaTitle });
            await Expect(card.Locator("[data-testid='favorite-button']")).ToBeVisibleAsync();
        }

        #region Advanced Search UI Tests

        [Test]
        public async Task MangaList_SortDropdown_ShouldBeVisibleAsync()
        {
            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Verify sort dropdown is visible - MudSelect renders as an input container
            var sortDropdown = Page.Locator(".manga-sort-select");
            await Expect(sortDropdown).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaList_HelpTooltip_ShouldExistAsync()
        {
            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Verify help icon button exists (for advanced search)
            var helpIcon = Page.Locator(".manga-toolbar button .mud-icon-root").First; // Help icon is in the first button after search
            await Expect(helpIcon).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaList_Search_ShouldFilterByTitleAsync()
        {
            // Create unique test manga
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var searchableTitle = $"UniqueSearchable{uniqueId}";
            var otherTitle = $"OtherManga{uniqueId}";
            var searchableManga = new
            {
                title = searchableTitle,
                description = "This manga should appear in search",
                filePath = $"C:/test/searchable_{uniqueId}.zip",
                fileHash = $"hash_searchable_{uniqueId}",
                thumbnailPath = "C:/test/thumb.jpg",
                language = "English"
            };

            var otherManga = new
            {
                title = otherTitle,
                description = "This should NOT match the search",
                filePath = $"C:/test/other_{uniqueId}.zip",
                fileHash = $"hash_other_{uniqueId}",
                thumbnailPath = "C:/test/thumb.jpg",
                language = "English"
            };

            var createSearchableResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = searchableManga });
            Assert.That(createSearchableResponse.Ok, Is.True, "Failed to create searchable manga test data");
            var createOtherResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = otherManga });
            Assert.That(createOtherResponse.Ok, Is.True, "Failed to create non-matching manga test data");

            // Navigate to manga library and wait for fresh data
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            var searchInput = Page.GetByPlaceholder("Search manga...");
            await Expect(searchInput).ToBeVisibleAsync();

            // Search first to find our unique manga (avoids pagination issues)
            await searchInput.FillAsync(uniqueId);
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q={uniqueId}"));

            // Both manga should be visible after search (they share the uniqueId)
            await Expect(Page.Locator(".manga-card", new() { HasText = searchableTitle })).ToBeVisibleAsync(new() { Timeout = 10000 });
            await Expect(Page.Locator(".manga-card", new() { HasText = otherTitle })).ToBeVisibleAsync(new() { Timeout = 10000 });

            // Now search more specifically for just the searchable manga
            await searchInput.FillAsync(searchableTitle);
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q={searchableTitle}"));

            // Searchable manga should still be visible
            await Expect(Page.Locator(".manga-card", new() { HasText = searchableTitle })).ToBeVisibleAsync();

            // Other manga should NOT be visible (filtered out by more specific search)
            await Expect(Page.Locator(".manga-card", new() { HasText = otherTitle })).ToHaveCountAsync(0);
        }

        [Test]
        public async Task MangaList_Sort_ShouldReorderByTitleAsync()
        {
            // Create manga with titles that sort differently
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var mangaA = new
            {
                title = $"AAA_First_{uniqueId}",
                description = "Should appear first when sorted A-Z",
                filePath = $"C:/test/aaa_{uniqueId}.zip",
                fileHash = $"hash_aaa_{uniqueId}",
                thumbnailPath = "C:/test/thumb.jpg",
                language = "English"
            };

            var mangaZ = new
            {
                title = $"ZZZ_Last_{uniqueId}",
                description = "Should appear last when sorted A-Z",
                filePath = $"C:/test/zzz_{uniqueId}.zip",
                fileHash = $"hash_zzz_{uniqueId}",
                thumbnailPath = "C:/test/thumb.jpg",
                language = "English"
            };

            // Create Z first so it has earlier dateAdded
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaZ });
            await Page.WaitForTimeoutAsync(100);
            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaA });

            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Search for our unique manga to filter to just these
            await Page.GetByPlaceholder("Search manga...").FillAsync(uniqueId);
            await Page.WaitForTimeoutAsync(500);

            // Get all visible manga cards
            var cards = Page.Locator(".manga-card");

            // Click sort dropdown and select Title A-Z
            var sortDropdown = Page.Locator(".manga-sort-select");
            await sortDropdown.ClickAsync();
            await Page.Locator(".mud-list-item", new() { HasText = "Title A-Z" }).ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(500);

            // After sorting by title A-Z, AAA should come before ZZZ
            var cardTexts = await cards.AllTextContentsAsync();
            var aaaIndex = cardTexts.ToList().FindIndex(t => t.Contains("AAA_First"));
            var zzzIndex = cardTexts.ToList().FindIndex(t => t.Contains("ZZZ_Last"));

            Assert.That(aaaIndex, Is.LessThan(zzzIndex), "After Title A-Z sort, AAA should appear before ZZZ");
        }

        [Test]
        public async Task MangaList_ClearFilters_ShouldRestoreDefaultSortAsync()
        {
            // Create manga for clear test
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var testManga = new
            {
                title = $"ClearTestManga_{uniqueId}",
                description = "Manga for clear filter test",
                filePath = $"C:/test/clear_{uniqueId}.zip",
                fileHash = $"hash_clear_{uniqueId}",
                thumbnailPath = "C:/test/thumb.jpg"
            };

            await ApiRequest.PostAsync("/api/Manga", new() { DataObject = testManga });

            // Navigate and search for our unique manga
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(1000);
            await Page.GetByPlaceholder("Search manga...").FillAsync(uniqueId);
            await Page.WaitForTimeoutAsync(500);

            // Apply a sort filter (Title A-Z)
            await Page.Locator(".manga-sort-select").ClickAsync();
            await Page.Locator(".mud-list-item", new() { HasText = "Title A-Z" }).ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(500);

            // Verify sort was applied (URL should have sort param)
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*[?&]sort=title_asc"));

            // Click Clear All button
            var closeButton = Page.Locator(".manga-clear-button");
            await closeButton.ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(500);

            // URL should no longer have the sort param (back to default)
            var url = Page.Url;
            Assert.That(url, Does.Not.Contain("sort=title_asc"), "Sort should be cleared");
        }

        [Test]
        public async Task MangaList_AdvancedSearch_Syntax_ShouldWorkAsync()
        {
            // Create manga with specific tags/artists
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var advancedTitle = $"Advanced{uniqueId}";
            var artistName = $"Artist{uniqueId}";
            var testManga = new
            {
                title = advancedTitle,
                description = "Complex search test",
                filePath = $"C:/test/adv_{uniqueId}.zip",
                fileHash = $"hash_adv_{uniqueId}",
                thumbnailPath = "C:/test/thumb.jpg",
                language = "English",
                mangaArtists = new[] { new { name = artistName } }
            };

            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = testManga });
            Assert.That(createResponse.Ok, Is.True, "Failed to create manga for advanced search syntax test");

            // Navigate to manga library
            await Page.GotoAsync(BaseUrl + "/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(1000);

            // Perform advanced search using "artist:" syntax
            var searchInput = Page.GetByPlaceholder("Search manga...");
            var artistSearch = $"artist:{artistName}";
            await searchInput.FillAsync(artistSearch);
            
            // Wait for URL to update (confirms search triggered)
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q=artist%3A{artistName}"), new() { Timeout = 5000 });

            // Should find our manga
            await Expect(Page.Locator(".manga-card", new() { HasText = advancedTitle })).ToBeVisibleAsync(new() { Timeout = 5000 });

            // Perform search with exclusion
            var excludeSearch = $"-{advancedTitle}";
            await searchInput.FillAsync(excludeSearch);
            
            // Wait for URL to update
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*[?&]q=-{advancedTitle}"), new() { Timeout = 5000 });

            // Should NOT find our manga
            await Expect(Page.Locator(".manga-card", new() { HasText = advancedTitle })).ToBeHiddenAsync(new() { Timeout = 5000 });
        }

        #endregion
        [System.Text.RegularExpressions.GeneratedRegex(".*manga")]
        private static partial System.Text.RegularExpressions.Regex MyRegex();
        [System.Text.RegularExpressions.GeneratedRegex("MangaReader")]
        private static partial System.Text.RegularExpressions.Regex MyRegex1();
        [System.Text.RegularExpressions.GeneratedRegex(".*manga")]
        private static partial System.Text.RegularExpressions.Regex MyRegex2();
    }
}
