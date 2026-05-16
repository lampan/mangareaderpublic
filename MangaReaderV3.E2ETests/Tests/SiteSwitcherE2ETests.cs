using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

/// <summary>
/// E2E tests for the site switcher feature that lets users navigate between
/// the old WASM app (served at /) and the new Blazor Web App (served at /new/)
/// through the Nginx gateway. These tests verify actual browser navigation,
/// not just component rendering.
/// </summary>
[TestFixture]
[Category("E2E")]
public class SiteSwitcherE2ETests : PlaywrightFixture
{
    protected override Task PerformAutoLoginAsync() => LoginAsAdminAllFrontendsAsync();

    #region Gateway Routing Tests

    [Test]
    public async Task Gateway_OldApp_ShouldLoadAtRoot()
    {
        // The old WASM app should be accessible at the gateway root
        await Page.GotoAsync($"{GatewayUrl}/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Should see manga cards or at least the app shell
        var appBar = Page.Locator(".mud-appbar");
        await Expect(appBar).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Verify we're on the old app (it has "MangaReader V3" in the title bar)
        await Expect(Page.Locator("text=MangaReader V3").First).ToBeVisibleAsync();

        // URL should be at gateway root (port 80 may be stripped from URL by browser)
        Assert.That(Page.Url, Does.Contain("/manga"));
        Assert.That(Page.Url, Does.Not.Contain("/new/"));
    }

    [Test]
    public async Task Gateway_NewApp_ShouldLoadAtNewPrefix()
    {
        // The new Blazor Web App should be accessible at /new/
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Should see the app shell with app bar
        var appBar = Page.Locator(".mud-appbar");
        await Expect(appBar).ToBeVisibleAsync(new() { Timeout = 15000 });

        // URL should contain /new/
        Assert.That(Page.Url, Does.Contain("/new/"));

        // Should NOT show "nothing at this address" error
        var errorAlert = Page.Locator("text=Sorry, there's nothing at this address");
        await Expect(errorAlert).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Gateway_NewAppRoot_ShouldShowMangaList()
    {
        // Visiting /new/ should show the manga list (we added @page "/" to MangaList)
        await Page.GotoAsync($"{GatewayUrl}/new/");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var appBar = Page.Locator(".mud-appbar");
        await Expect(appBar).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Should NOT show "nothing at this address" error
        var errorAlert = Page.Locator("text=Sorry, there's nothing at this address");
        await Expect(errorAlert).ToHaveCountAsync(0);
    }

    #endregion

    #region Site Switcher Navigation Tests

    [Test]
    public async Task OldApp_SwitchButton_ShouldNavigateToNewApp()
    {
        // Start on old app through gateway
        await Page.GotoAsync($"{GatewayUrl}/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        await SwitchVersionAsync("switch-to-new", new System.Text.RegularExpressions.Regex(@".*/new/manga"));

        var errorAlert = Page.Locator("text=Sorry, there's nothing at this address");
        await Expect(errorAlert).ToHaveCountAsync(0);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    [Test]
    public async Task NewApp_SwitchButton_ShouldNavigateToOldApp()
    {
        // Start on new app through gateway
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Use a regex that explicitly excludes /new/ so we don't pass on a no-op click.
        await SwitchVersionAsync("switch-to-classic", new System.Text.RegularExpressions.Regex(@"^(?!.*\/new\/).*\/manga$"));

        Assert.That(Page.Url, Does.Not.Contain("/new/"));
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    [Test]
    public async Task SiteSwitcher_RoundTrip_ShouldWorkBothWays()
    {
        // Start on old app
        await Page.GotoAsync($"{GatewayUrl}/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Step 1: Switch to new app
        await SwitchVersionAsync("switch-to-new", new System.Text.RegularExpressions.Regex(@".*/new/manga"));
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Step 2: Switch back to old app
        await SwitchVersionAsync("switch-to-classic", new System.Text.RegularExpressions.Regex(@"^(?!.*\/new\/).*\/manga$"));
        Assert.That(Page.Url, Does.Not.Contain("/new/"));
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });

        // Step 3: Switch to new app AGAIN (this was the failing case)
        await SwitchVersionAsync("switch-to-new", new System.Text.RegularExpressions.Regex(@".*/new/manga"));

        var errorAlert = Page.Locator("text=Sorry, there's nothing at this address");
        await Expect(errorAlert).ToHaveCountAsync(0);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    [Test]
    public async Task OldApp_SwitchButton_ShouldPreserveMangaDetailPath()
    {
        // Navigate to a manga detail page on old app
        await Page.GotoAsync($"{GatewayUrl}/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Wait for manga cards and click the first one to get to a detail page
        var firstCard = Page.GetByTestId("manga-card").First;
        await Expect(firstCard).ToBeVisibleAsync(new() { Timeout = 15000 });
        await firstCard.ClickAsync();

        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/manga/\d+"), new() { Timeout = 10000 });

        // Capture the current path (e.g. /manga/123)
        var oldUri = new System.Uri(Page.Url);
        var detailPath = oldUri.PathAndQuery;

        // Switch to new app — should preserve the detail path
        await SwitchVersionAsync("switch-to-new",
            new System.Text.RegularExpressions.Regex($@".*/new{System.Text.RegularExpressions.Regex.Escape(detailPath)}"));
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    [Test]
    public async Task NewApp_SwitchButton_ShouldPreserveMangaDetailPath()
    {
        // Navigate to a manga detail page on new app
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Click the first manga card
        var firstCard = Page.GetByTestId("manga-card").First;
        await Expect(firstCard).ToBeVisibleAsync(new() { Timeout = 15000 });
        await firstCard.ClickAsync();

        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@".*/new/manga/\d+"), new() { Timeout = 10000 });

        // Extract the manga ID from the path
        var newUri = new System.Uri(Page.Url);
        var pathAfterNew = newUri.AbsolutePath.Replace("/new", "");

        // Switch to classic app — should preserve the detail path (without /new/ prefix)
        await SwitchVersionAsync("switch-to-classic",
            new System.Text.RegularExpressions.Regex($@"^(?!.*\/new\/).*{System.Text.RegularExpressions.Regex.Escape(pathAfterNew)}$"));
        await Expect(Page).ToHaveURLAsync(
            new System.Text.RegularExpressions.Regex($@".*{System.Text.RegularExpressions.Regex.Escape(pathAfterNew)}$"),
            new() { Timeout = 15000 });
        Assert.That(Page.Url, Does.Not.Contain("/new/"));
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 10000 });
    }

    #endregion

    #region New App Internal Navigation Tests

    [Test]
    public async Task NewApp_MangaListNavLinks_ShouldNotCrash()
    {
        // Navigate to new app manga list
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Wait for manga cards to load (or empty state)
        await Page.WaitForTimeoutAsync(3000);

        // Click Library nav link — should stay on new app, not crash
        var libraryLink = Page.Locator(".mud-nav-link", new() { HasText = "Library" });
        await Expect(libraryLink).ToBeVisibleAsync(new() { Timeout = 5000 });
        await libraryLink.ClickAsync();

        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Should still be on new app with /new/ prefix
        Assert.That(Page.Url, Does.Contain("/new/"));

        // No JS errors — app bar still visible
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync();
    }

    [Test]
    public async Task NewApp_FavoritesNavLink_ShouldNavigateWithinNewApp()
    {
        // Navigate to new app
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync(new() { Timeout = 15000 });

        // Click Favorites nav link
        var favoritesLink = Page.Locator(".mud-nav-link", new() { HasText = "Favorites" });
        await Expect(favoritesLink).ToBeVisibleAsync(new() { Timeout = 5000 });
        await favoritesLink.ClickAsync();

        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Should navigate within new app — URL should contain /new/
        Assert.That(Page.Url, Does.Contain("/new/"));

        // Should not crash — app bar still visible
        await Expect(Page.Locator(".mud-appbar")).ToBeVisibleAsync();
    }

    #endregion

    #region Shared Auth Tests

    [Test]
    public async Task SharedAuth_LoginOnOldApp_ShouldPersistToNewApp()
    {
        // Login on old app through gateway
        await Page.GotoAsync($"{GatewayUrl}/login");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Page.GetByLabel("Email").FillAsync("admin@example.com");
        await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
        await Page.ClickAsync("button:has-text('Login')");

        // Wait for login to complete and token to be stored in localStorage
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Page.WaitForTimeoutAsync(3000);

        // Verify the token exists in localStorage before switching
        var hasToken = await Page.EvaluateAsync<bool>("() => !!localStorage.getItem('authToken')");
        Assert.That(hasToken, Is.True, "Auth token should be stored in localStorage after login");

        // Now navigate to new app — same origin means shared localStorage
        await Page.GotoAsync($"{GatewayUrl}/new/manga");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Page.WaitForTimeoutAsync(3000);

        // Verify token is still accessible from the new app (same origin)
        var hasTokenOnNewApp = await Page.EvaluateAsync<bool>("() => !!localStorage.getItem('authToken')");
        Assert.That(hasTokenOnNewApp, Is.True, "Auth token should be accessible from new app (same origin via gateway)");

        // The new app should see the token and show the Logout button (not Login)
        // This confirms the auth state provider picked up the shared token
        var logoutBtn = Page.Locator("button:has-text('Logout')");
        var loginBtn = Page.Locator("a:has-text('Login'), button:has-text('Login')");

        // Either Logout is visible (authenticated) or Login is visible (not authenticated)
        var isAuthenticated = await logoutBtn.IsVisibleAsync();
        if (!isAuthenticated)
        {
            // Auth state might still be resolving — wait a bit more
            await Page.WaitForTimeoutAsync(3000);
            isAuthenticated = await logoutBtn.IsVisibleAsync();
        }

        Assert.That(isAuthenticated, Is.True,
            "New app should recognize the shared auth token and show Logout button");
    }

    #endregion
}
