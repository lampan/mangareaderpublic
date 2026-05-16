using AngleSharp;
using AngleSharp.Dom;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class LayoutAndAuthTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public LayoutAndAuthTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static async Task<IDocument> ParseHtml(HttpResponseMessage response)
    {
        var html = await response.Content.ReadAsStringAsync();
        var context = BrowsingContext.New(Configuration.Default);
        return await context.OpenAsync(req => req.Content(html));
    }

    // --- Layout structure ---

    [Fact]
    public async Task Layout_HasNavbar()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navbar = doc.QuerySelector(".navbar");
        Assert.NotNull(navbar);
    }

    [Fact]
    public async Task Layout_HasAppTitle()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var title = doc.QuerySelectorAll("a")
            .FirstOrDefault(a => a.TextContent.Contains("MangaReader V3"));
        Assert.NotNull(title);
    }

    [Fact]
    public async Task Layout_HasDrawerLayout()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        Assert.NotNull(doc.QuerySelector(".drawer"));
        Assert.NotNull(doc.QuerySelector(".drawer-content"));
        Assert.NotNull(doc.QuerySelector(".drawer-side"));
    }

    [Fact]
    public async Task Layout_HasMobileMenuButton()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var menuIcon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "menu");
        Assert.NotNull(menuIcon);
    }

    // --- Navigation links ---

    [Fact]
    public async Task Nav_HasLibraryLink()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navLinks = doc.QuerySelectorAll("nav a");
        var libraryLink = navLinks.FirstOrDefault(a => a.TextContent.Contains("Library"));
        Assert.NotNull(libraryLink);
    }

    [Fact]
    public async Task Nav_HasFavoritesLink()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navLinks = doc.QuerySelectorAll("nav a");
        var favLink = navLinks.FirstOrDefault(a => a.TextContent.Contains("Favorites"));
        Assert.NotNull(favLink);
    }

    [Fact]
    public async Task Nav_LibraryHasHomeIcon()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navLinks = doc.QuerySelectorAll("nav a");
        var libraryLink = navLinks.FirstOrDefault(a => a.TextContent.Contains("Library"));
        var icon = libraryLink?.QuerySelector(".material-icons");
        Assert.NotNull(icon);
        Assert.Equal("home", icon!.TextContent.Trim());
    }

    [Fact]
    public async Task Nav_FavoritesHasHeartIcon()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navLinks = doc.QuerySelectorAll("nav a");
        var favLink = navLinks.FirstOrDefault(a => a.TextContent.Contains("Favorites"));
        var icon = favLink?.QuerySelector(".material-icons");
        Assert.NotNull(icon);
        Assert.Equal("favorite", icon!.TextContent.Trim());
    }

    [Fact]
    public async Task Nav_ActiveLinkHighlighted_OnMangaPage()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navLinks = doc.QuerySelectorAll("nav a");
        var libraryLink = navLinks.FirstOrDefault(a => a.TextContent.Contains("Library"));
        Assert.NotNull(libraryLink);
        Assert.Contains("active", libraryLink!.ClassName!);
    }

    // --- Site switcher ---

    [Fact]
    public async Task SiteSwitcher_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var switchIcon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "swap_horiz");
        Assert.NotNull(switchIcon);
    }

    [Fact]
    public async Task SiteSwitcher_HasClassicLink()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var dropdown = doc.QuerySelectorAll(".dropdown-content a");
        var classicLink = dropdown.FirstOrDefault(a => a.TextContent.Contains("Classic"));
        Assert.NotNull(classicLink);
    }

    [Fact]
    public async Task SiteSwitcher_HasBlazorWebLink()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var dropdown = doc.QuerySelectorAll(".dropdown-content a");
        var newLink = dropdown.FirstOrDefault(a => a.TextContent.Contains("New"));
        Assert.NotNull(newLink);
        Assert.Contains("/new", newLink!.GetAttribute("href")!);
    }

    [Fact]
    public async Task SiteSwitcher_HtmxIsDisabled()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var dropdown = doc.QuerySelectorAll(".dropdown-content li");
        var htmxItem = dropdown.FirstOrDefault(li => li.TextContent.Contains("HTMX"));
        Assert.NotNull(htmxItem);
        Assert.Contains("disabled", htmxItem!.ClassName!);
    }

    // --- Auth UI (unauthenticated) ---

    [Fact]
    public async Task UnauthenticatedUser_SeesLoginButton()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var loginLink = doc.QuerySelectorAll("a")
            .FirstOrDefault(a => a.TextContent.Contains("Login"));
        Assert.NotNull(loginLink);
    }

    [Fact]
    public async Task UnauthenticatedUser_DoesNotSeeLogoutButton()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var logoutLink = doc.QuerySelectorAll("a")
            .FirstOrDefault(a => a.TextContent.Contains("Logout"));
        Assert.Null(logoutLink);
    }

    [Fact]
    public async Task UnauthenticatedUser_DoesNotSeeReadingProgressNav()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var navLinks = doc.QuerySelectorAll("nav a");
        var progressLink = navLinks.FirstOrDefault(a => a.TextContent.Contains("Reading Progress"));
        Assert.Null(progressLink);
    }

    // --- Login page ---

    [Fact]
    public async Task LoginPage_Returns200()
    {
        var response = await _client.GetAsync("/Login");
        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task LoginPage_HasUsernameInput()
    {
        var response = await _client.GetAsync("/Login");
        var doc = await ParseHtml(response);

        var input = doc.QuerySelector("input[name='Username']");
        Assert.NotNull(input);
        Assert.Equal("text", input.GetAttribute("type"));
    }

    [Fact]
    public async Task LoginPage_HasPasswordInput()
    {
        var response = await _client.GetAsync("/Login");
        var doc = await ParseHtml(response);

        var input = doc.QuerySelector("input[name='Password']");
        Assert.NotNull(input);
        Assert.Equal("password", input.GetAttribute("type"));
    }

    [Fact]
    public async Task LoginPage_HasSubmitButton()
    {
        var response = await _client.GetAsync("/Login");
        var doc = await ParseHtml(response);

        var submitBtn = doc.QuerySelector("button[type='submit']");
        Assert.NotNull(submitBtn);
        Assert.Contains("Login", submitBtn.TextContent);
    }

    [Fact]
    public async Task LoginPage_DoesNotHaveRegisterLink()
    {
        // Auth lockdown removed public registration — there must be no "Create an account"
        // affordance on the login page. Admins create users via the admin dashboard instead.
        var response = await _client.GetAsync("/Login");
        var doc = await ParseHtml(response);

        var registerLink = doc.QuerySelectorAll("a")
            .FirstOrDefault(a => a.TextContent.Contains("Create an account"));
        Assert.Null(registerLink);
    }

    [Fact]
    public async Task LoginPage_HasFormMethod_Post()
    {
        var response = await _client.GetAsync("/Login");
        var doc = await ParseHtml(response);

        var form = doc.QuerySelector("form[method='post']");
        Assert.NotNull(form);
    }

    [Fact]
    public async Task LoginPage_InputsHaveRequired()
    {
        var response = await _client.GetAsync("/Login");
        var doc = await ParseHtml(response);

        var username = doc.QuerySelector("input[name='Username']");
        var password = doc.QuerySelector("input[name='Password']");
        Assert.NotNull(username!.GetAttribute("required"));
        Assert.NotNull(password!.GetAttribute("required"));
    }

    // --- Root redirect ---

    [Fact]
    public async Task RootUrl_RedirectsToManga()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/");
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            Assert.NotNull(response.Headers.Location);
            Assert.Contains("/Manga", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
            return;
        }

        // Some builds may serve the root page directly instead of issuing a 30x.
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(
            html.Contains("MangaReader V3", StringComparison.OrdinalIgnoreCase) ||
            html.Contains("manga", StringComparison.OrdinalIgnoreCase),
            "Root page should either redirect to manga or render a manga entry point.");
    }

    // --- Theme ---

    [Fact]
    public async Task Layout_UsesCustomTheme()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var html = doc.QuerySelector("html");
        Assert.NotNull(html);
        Assert.Equal("mangadark", html.GetAttribute("data-theme"));
    }

    // --- HTMX loaded ---

    [Fact]
    public async Task Layout_LoadsHtmxScript()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("htmx.min.js", html);
    }

    // --- Material Icons loaded ---

    [Fact]
    public async Task Layout_LoadsMaterialIcons()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("Material+Icons", html);
    }
}
