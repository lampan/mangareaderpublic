using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using MangaReaderV3.E2ETests.Fixtures;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class FavoritesMockTests : PlaywrightFixture
    {
        private async Task SetupAuthenticatedState()
        {
            TestContext.Out.WriteLine($"Setting up auth state via UI Login at {BaseUrl}");

            await Page.GotoAsync($"{BaseUrl}/login", new() { WaitUntil = WaitUntilState.NetworkIdle });
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("password");
            await Page.ClickAsync("button:has-text('Login')");

            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($"{BaseUrl}/?$"));
            TestContext.Out.WriteLine("Login successful, redirected to home.");
        }

        [SetUp]
        public async Task Setup()
        {
            Page.Console += (_, msg) => TestContext.Out.WriteLine($"BROWSER CONSOLE: {msg.Type}: {msg.Text}");
            Page.Request += (_, req) => TestContext.Out.WriteLine($"API REQUEST: {req.Method} {req.Url}");
            Page.Response += (_, res) =>
            {
                if (res.Status >= 400) TestContext.Out.WriteLine($"API ERROR: {res.Status} {res.Url}");
            };

            // Mock Login
            await Page.RouteAsync("**/api/Auth/login", async route =>
            {
                // Create a JWT with the implicit full URI role claim
                var payload = new Dictionary<string, object>
                {
                    { "sub", "1" },
                    { "name", "admin" },
                    { "http://schemas.microsoft.com/ws/2008/06/identity/claims/role", "Admin" },
                    { "exp", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() }
                };
                var payloadJson = JsonSerializer.Serialize(payload);
                var payloadBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payloadJson)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                var jwt = $"hdr.{payloadBase64}.sig";

                var response = new
                {
                    accessToken = jwt,
                    refreshToken = "dummy_refresh",
                    expiresAt = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(),
                    userId = "1",
                    username = "admin"
                };

                await route.FulfillAsync(new()
                {
                    Status = 200,
                    Body = JsonSerializer.Serialize(response),
                    ContentType = "application/json"
                });
            });

            // Global Mocks
            await Page.RouteAsync("**/api/Manga/search/advanced", async route =>
            {
                TestContext.Out.WriteLine($"MOCK INTERCEPTED: {route.Request.Url}");
                var response = new
                {
                    items = new[]
                    {
                        new {
                            mangaId = 1,
                            title = "Test Manga",
                            description = "Test Desc",
                            mangaAuthors = new[] { new { name = "Test Author" } },
                            thumbnailPath = "http://localhost:5002/api/Manga/thumbnail/1"
                        }
                    },
                    totalCount = 1,
                    pageNumber = 1,
                    pageSize = 20,
                    totalPages = 1
                };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(response), ContentType = "application/json" });
            });

            await Page.RouteAsync("**/api/Manga/categories", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "[]", ContentType = "application/json" });
            });

            await Page.RouteAsync("**/api/Manga/thumbnail/**", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "", ContentType = "image/jpeg" });
            });

            // Mock favorites status (empty by default)
            await Page.RouteAsync("**/api/Favorites/my", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "[]", ContentType = "application/json" });
            });
        }

        [Test]
        public async Task FavoriteIndicator_ShouldShowFilledHeart_WhenMangaIsFavorited()
        {
            // 1. Mock favorites to include our test manga (mangaId = 1)
            await Page.RouteAsync("**/api/Favorites/my", async route =>
            {
                var favorites = new[] { new { mangaId = 1 } };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(favorites), ContentType = "application/json" });
            });

            // 2. Auth and Navigate
            await SetupAuthenticatedState();
            await Page.GotoAsync($"{BaseUrl}/manga", new() { WaitUntil = WaitUntilState.NetworkIdle });

            // 3. Verify Filled Heart exists
            var filledHeart = Page.Locator(".favorite-indicator .mud-icon-root").First;
            await Expect(filledHeart).ToBeVisibleAsync();

            // Verify Ghost Heart does NOT exist
            var ghostHeart = Page.Locator(".favorite-indicator-ghost");
            await Expect(ghostHeart).ToHaveCountAsync(0);
        }

        [Test]
        public async Task FavoriteIndicator_ShouldShowGhostHeart_WhenMangaIsNotFavorited()
        {
            // 1. Mock favorites to be empty
            await Page.RouteAsync("**/api/Favorites/my", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "[]", ContentType = "application/json" });
            });

            // 2. Auth and Navigate
            await SetupAuthenticatedState();
            await Page.GotoAsync($"{BaseUrl}/manga", new() { WaitUntil = WaitUntilState.NetworkIdle });

            // 3. Verify Ghost Heart exists (hover may be needed but it's in DOM)
            var ghostHeart = Page.Locator(".favorite-indicator-ghost").First;
            await Expect(ghostHeart).ToBeVisibleAsync();

            // Verify Filled Heart does NOT exist
            var filledHeart = Page.Locator(".favorite-indicator");
            await Expect(filledHeart).ToHaveCountAsync(0);
        }

        [Test]
        public async Task AddToFavorite_ShouldShowSuccessSnackbar_WithMockedBackend()
        {
            // 3. Mock Favorite Categories (Favorites API)
            await Page.RouteAsync("**/api/Favorites/categories", async route =>
            {
                var categories = new[]
                {
                    new { favoriteCategoryId = 1, name = "Reading", userId = "test-user" }
                };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(categories), ContentType = "application/json" });
            });

            // 4. Mock Add Favorite
            await Page.RouteAsync("**/api/Favorites/add", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "{}", ContentType = "application/json" });
            });

            // Login first
            await SetupAuthenticatedState();

            // 6. Navigate to Library
            await Page.GotoAsync($"{BaseUrl}/manga", new() { WaitUntil = WaitUntilState.NetworkIdle });

            // Wait for manga to appear
            await Expect(Page.GetByText("Test Manga")).ToBeVisibleAsync();

            // 7. Click Heart icon (Ghost indicator) to open dialog
            // Use data-testid for reliability
            var favoriteButton = Page.GetByTestId("favorite-button").First;
            await favoriteButton.ClickAsync();

            // 8. Verify Dialog opens
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Add to Favorites" }).First).ToBeVisibleAsync();

            // 9. Select category in MudList
            await Page.GetByText("Reading", new() { Exact = true }).First.ClickAsync(new() { Force = true });

            // 10. Click Add button
            await Page.GetByRole(AriaRole.Dialog).Filter(new() { HasText = "Add to Favorites" }).Last.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();

            // 11. Verify success snackbar
            await Expect(Page.Locator(".mud-snackbar").Last).ToContainTextAsync("Added to Reading!");
        }

        [Test]
        public async Task FavoritesPage_ShouldDisplayCategories_WithMockedBackend()
        {
            // 1. Mock Categories
            await Page.RouteAsync("**/api/Favorites/categories", async route =>
            {
                var categories = new[]
                {
                    new { favoriteCategoryId = 1, name = "Reading List", userId = "test-user" },
                    new { favoriteCategoryId = 2, name = "Finished", userId = "test-user" }
                };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(categories), ContentType = "application/json" });
            });

            // Login first
            await SetupAuthenticatedState();

            // 2. Navigate to Favorites
            await Page.GotoAsync($"{BaseUrl}/favorites", new() { WaitUntil = WaitUntilState.NetworkIdle });

            // 3. Verify categories appear
            await Expect(Page.GetByText("Reading List")).ToBeVisibleAsync();
            await Expect(Page.GetByText("Finished")).ToBeVisibleAsync();
        }

        [Test]
        public async Task FavoritesButton_ShouldBeHidden_WhenNotAuthenticated()
        {
            // 1. Arrange & Mock API
            await Page.RouteAsync("**/api/Manga/search/advanced", async route =>
            {
                var result = new
                {
                    items = new[]
                    {
                        new { mangaId = 1, title = "Test Manga", coverImage = "test.jpg" }
                    },
                    totalCount = 1
                };
                await route.FulfillAsync(new() { Status = 200, Body = JsonSerializer.Serialize(result), ContentType = "application/json" });
            });

            await Page.RouteAsync("**/api/Manga/categories", async route =>
           {
               await route.FulfillAsync(new() { Status = 200, Body = "[]", ContentType = "application/json" });
           });

            await Page.RouteAsync("**/api/Favorites/categories", async route =>
            {
                await route.FulfillAsync(new() { Status = 401 }); // Ensure unauthorized response
            });


            // 2. Navigate to Manga List (without logging in)
            await Page.GotoAsync(BaseUrl + "/manga");
            // Wait for manga list to load
            await Expect(Page.GetByText("Test Manga")).ToBeVisibleAsync();

            // 3. Verify Heart Icon is NOT present
            var heartIcon = Page.GetByRole(AriaRole.Button).Filter(new() { Has = Page.Locator("path[d^='M16.5 3C']").Or(Page.Locator(".mud-icon-root.mud-svg-icon.mud-inherit-text.mud-icon-size-small")) });
            // Correct locator for the specific heart icon button
            // The button has Icon="@Icons.Material.Filled.FavoriteBorder"
            // We can check if the specific button with FavoriteBorder icon exists.

            // Simpler: Check if any button with the specific OnClick handler structure exists (hard to do in black box)
            // Or look for the MudIconButton with the specific icon class.

            // Better: Look for the button with the aria-label or just the icon path if known, 
            // but MudBlazor icons are SVGs. 
            // The best way is to locate the manga card and ensure it *doesn't* contain the heart button.

            var mangaCard = Page.Locator(".manga-card").First;
            var favoriteButton = mangaCard.Locator("button").Filter(new() { Has = Page.Locator("svg") });
            // The card has "Read" button (text "Read") and "Favorite" button (icon only).

            // "Read" button has text "Read". Favorite button does not.
            var buttons = mangaCard.GetByRole(AriaRole.Button);
            var count = await buttons.CountAsync();

            // Verify only "Read" button exists
            await Expect(buttons.Filter(new() { HasText = "Read" })).ToBeVisibleAsync();
            await Expect(buttons.Filter(new() { HasNotText = "Read" })).ToHaveCountAsync(0);

            // Alternatively, verify specifically the favorite button is missing.
            // The favorite button is the second button in .manga-card-actions if present.
            // The Read button is .manga-card-read-btn.

            var favBtn = mangaCard.Locator(".mud-icon-button");
            await Expect(favBtn).ToHaveCountAsync(0);
        }
        [Test]
        public async Task Dialog_ShouldCloseAndShowError_WhenApiReturns401()
        {
            // 1. Mock API to return 401 for Favorites/categories
            // This happens when the dialog opens and tries to fetch categories
            await Page.RouteAsync("**/api/Favorites/categories", async route =>
            {
                await route.FulfillAsync(new() { Status = 401 });
            });

            // 2. Use standard UI Login (simulates real user flow)
            await SetupAuthenticatedState();

            // 3. Navigate to Manga List
            await Page.GotoAsync($"{BaseUrl}/manga", new() { WaitUntil = WaitUntilState.NetworkIdle });
            await Expect(Page.GetByText("Test Manga")).ToBeVisibleAsync();

            // 4. Open Dialog via heart icon
            var favoriteIndicator = Page.Locator(".favorite-indicator-ghost").First;
            await favoriteIndicator.ClickAsync();

            // 5. Verify Error Snackbar
            await Expect(Page.Locator(".mud-snackbar").Last).ToContainTextAsync("You must be logged in to manage favorites.");

            // 6. Verify Dialog Closes
            await Expect(Page.GetByRole(AriaRole.Dialog).Filter(new() { HasText = "Add to Favorites" })).ToHaveCountAsync(0, new() { Timeout = 3000 });
        }
        [Test]
        public async Task DoubleClick_ShouldOnlyOpenOneDialog()
        {
            // 1. Mock API (Success case to keep dialog open for inspection)
            await Page.RouteAsync("**/api/Favorites/categories", async route =>
            {
                await route.FulfillAsync(new() { Status = 200, Body = "[{\"favoriteCategoryId\":1,\"name\":\"Reading\",\"userId\":\"1\"}]", ContentType = "application/json" });
            });

            // 2. Auth
            await SetupAuthenticatedState();

            // 3. Go to manga list
            await Page.GotoAsync($"{BaseUrl}/manga", new() { WaitUntil = WaitUntilState.NetworkIdle });

            // 4. Double click logic
            // Use data-testid for reliability
            var favoriteButton = Page.GetByTestId("favorite-button").Last;

            // We want to simulate rapid clicks. 
            // Note: Playwright's ClickAsync waits for actionability. 
            // The first click succeeds, the second one might be intercepted by the overlay.
            // We use Force: true for the second click to ensure it's "attempted" even if overlay is visible,
            // or we can just accept that it might throw if intercepted, which is fine as long as we only have 1 dialog.
            // We race two clicks. One Standard (to verify actionability), one Forced (to ensure event firing in race).
            // This forces the "Double Click" condition.
            var t1 = favoriteButton.ClickAsync();
            var t2 = favoriteButton.ClickAsync(new() { Force = true });

            try
            {
                // Wait for the standard click. It will either succeed (dialog opens) 
                // or eventually fail/timeout because t2 opened the dialog and blocked t1.
                // We use a safe timeout to stop waiting if it gets blocked.
                await t1.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch
            {
                // Ignore all exceptions (Timeout, Interception, etc.)
                // The goal is just to start the interactions.
            }

            // 5. Verify only ONE dialog exists
            // If debounce fails, we might see 2 dialogs or generic ambiguity error if we try to locate one.
            await Expect(Page.GetByRole(AriaRole.Dialog).Filter(new() { HasText = "Add to Favorites" })).ToHaveCountAsync(1);
        }
    }
}
