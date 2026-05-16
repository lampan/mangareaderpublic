using AngleSharp;
using AngleSharp.Dom;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class FavoritesPageTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client; // unauthenticated, shared for read-only tests

    public FavoritesPageTests(CustomWebApplicationFactory factory)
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

    /// <summary>Creates a fresh client and logs in via the Login page form.</summary>
    private async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = _factory.CreateClient();

        var loginGet = await client.GetAsync("/Login");
        var loginDoc = await ParseHtml(loginGet);
        var token = loginDoc.QuerySelector("input[name='__RequestVerificationToken']")?.GetAttribute("value");

        var form = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("__RequestVerificationToken", token ?? ""),
            new KeyValuePair<string, string>("Username", "tester"),
            new KeyValuePair<string, string>("Password", "password")
        ]);
        await client.PostAsync("/Login", form);

        return client;
    }

    // ── Unauthenticated — GET /Favorites ─────────────────────────────────────

    [Fact]
    public async Task FavoritesPage_Unauthenticated_RedirectsToLogin()
    {
        var response = await _client.GetAsync("/Favorites");

        // AllowAutoRedirect=true follows the 302 to /Login; we land on the login page
        response.EnsureSuccessStatusCode();
        var doc = await ParseHtml(response);
        Assert.NotNull(doc.QuerySelector("input[name='Username']"));
    }

    // ── Unauthenticated — handler endpoints return 401 ────────────────────────

    [Fact]
    public async Task FavoritesModal_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/Favorites?handler=Modal&mangaId=1");

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task FavoritesToggle_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await _client.PostAsync(
            "/Favorites?handler=Toggle&mangaId=1&categoryName=Reading&add=true",
            new StringContent(string.Empty));

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task FavoritesCreatePageCategory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await _client.PostAsync(
            "/Favorites?handler=CreatePageCategory",
            new FormUrlEncodedContent([new("name", "New")]));

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task FavoritesDeleteCategory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await _client.PostAsync(
            "/Favorites?handler=DeleteCategory&categoryId=1",
            new StringContent(string.Empty));

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task FavoritesCategoryManga_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/Favorites?handler=CategoryManga&categoryId=1&categoryName=Reading");

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ── Authenticated — GET /Favorites ────────────────────────────────────────

    [Fact]
    public async Task FavoritesPage_Authenticated_Returns200()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FavoritesPage_Authenticated_ShowsCategories()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");
        var doc = await ParseHtml(response);

        Assert.Contains("Reading", doc.DocumentElement.TextContent);
        Assert.Contains("Completed", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task FavoritesPage_Authenticated_HasCreateCategoryForm()
    {
        _factory.MockHandler.FavoriteCategories = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");
        var doc = await ParseHtml(response);

        var form = doc.QuerySelectorAll("form")
            .FirstOrDefault(f => f.GetAttribute("hx-post")?.Contains("CreatePageCategory") == true);
        Assert.NotNull(form);
    }

    [Fact]
    public async Task FavoritesPage_Authenticated_EmptyState_ShowsBrowseLibraryLink()
    {
        _factory.MockHandler.FavoriteCategories = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");
        var doc = await ParseHtml(response);

        var browseLink = doc.QuerySelectorAll("a")
            .FirstOrDefault(a => a.TextContent.Contains("Browse Library"));
        Assert.NotNull(browseLink);
    }

    [Fact]
    public async Task FavoritesPage_Authenticated_CategoryCard_HasViewButton_WithHtmxGet()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");
        var doc = await ParseHtml(response);

        var viewBtn = doc.QuerySelectorAll("[hx-get]")
            .FirstOrDefault(e => e.GetAttribute("hx-get")?.Contains("CategoryManga") == true);
        Assert.NotNull(viewBtn);
    }

    [Fact]
    public async Task FavoritesPage_Authenticated_CategoryCard_HasDeleteButton_WithHtmxPost()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");
        var doc = await ParseHtml(response);

        var deleteBtn = doc.QuerySelectorAll("[hx-post]")
            .FirstOrDefault(e => e.GetAttribute("hx-post")?.Contains("DeleteCategory") == true);
        Assert.NotNull(deleteBtn);
        Assert.NotNull(deleteBtn!.GetAttribute("hx-confirm"));
    }

    [Fact]
    public async Task FavoritesPage_Authenticated_CategoryCard_HasCorrectId()
    {
        _factory.MockHandler.FavoriteCategories = [new(7, "Wishlist")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites");
        var doc = await ParseHtml(response);

        var card = doc.QuerySelector("#fav-category-7");
        Assert.NotNull(card);
    }

    // ── Authenticated — GET /Favorites?handler=Modal ──────────────────────────

    [Fact]
    public async Task FavoritesModal_Authenticated_ReturnsHtml()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");

        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Favorites", html);
    }

    [Fact]
    public async Task FavoritesModal_Authenticated_ShowsCategoryButtons()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        _factory.MockHandler.MyFavorites = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");
        var doc = await ParseHtml(response);

        Assert.Contains("Reading", doc.DocumentElement.TextContent);
        Assert.Contains("Completed", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task FavoritesModal_Authenticated_ToggleButton_HasHtmxPost()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");
        var doc = await ParseHtml(response);

        var toggleBtn = doc.QuerySelectorAll("[hx-post]")
            .FirstOrDefault(e => e.GetAttribute("hx-post")?.Contains("Toggle") == true);
        Assert.NotNull(toggleBtn);
    }

    [Fact]
    public async Task FavoritesModal_Authenticated_ShowsFavoriteIcon_WhenMangaIsInCategory()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");
        var doc = await ParseHtml(response);

        var buttons = doc.QuerySelectorAll("[hx-post*='Toggle']").ToList();
        var readingBtn = buttons.FirstOrDefault(b => b.TextContent.Contains("Reading"));
        Assert.NotNull(readingBtn);
        Assert.Contains("btn-error", readingBtn!.ClassName);
    }

    [Fact]
    public async Task FavoritesModal_Authenticated_ShowsUnfavoritedIcon_WhenMangaNotInCategory()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");
        var doc = await ParseHtml(response);

        var buttons = doc.QuerySelectorAll("[hx-post*='Toggle']").ToList();
        var completedBtn = buttons.FirstOrDefault(b => b.TextContent.Contains("Completed"));
        Assert.NotNull(completedBtn);
        Assert.DoesNotContain("btn-error", completedBtn!.ClassName ?? "");
    }

    [Fact]
    public async Task FavoritesModal_Authenticated_HasNewCategoryForm()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");
        var doc = await ParseHtml(response);

        var createForm = doc.QuerySelectorAll("form")
            .FirstOrDefault(f => f.GetAttribute("hx-post")?.Contains("CreateModalCategory") == true);
        Assert.NotNull(createForm);
    }

    [Fact]
    public async Task FavoritesModal_Authenticated_HasCloseButton()
    {
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=Modal&mangaId=1");
        var doc = await ParseHtml(response);

        var closeBtn = doc.QuerySelectorAll("button")
            .FirstOrDefault(b => b.TextContent.Contains("Close"));
        Assert.NotNull(closeBtn);
    }

    // ── Authenticated — POST /Favorites?handler=Toggle ────────────────────────

    [Fact]
    public async Task FavoritesToggle_Authenticated_Returns200()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.PostAsync(
            "/Favorites?handler=Toggle&mangaId=1&categoryName=Reading&add=true",
            new StringContent(string.Empty));

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FavoritesToggle_Authenticated_ReturnsModalPartialHtml()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.PostAsync(
            "/Favorites?handler=Toggle&mangaId=1&categoryName=Reading&add=true",
            new StringContent(string.Empty));

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Favorites", html);
        Assert.Contains("Reading", html);
    }

    // ── Authenticated — POST /Favorites?handler=CreatePageCategory ───────────

    [Fact]
    public async Task FavoritesCreatePageCategory_Authenticated_Returns200()
    {
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.PostAsync(
            "/Favorites?handler=CreatePageCategory",
            new FormUrlEncodedContent([new("name", "Wishlist")]));

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FavoritesCreatePageCategory_Authenticated_SetsHxRefreshHeader()
    {
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.PostAsync(
            "/Favorites?handler=CreatePageCategory",
            new FormUrlEncodedContent([new("name", "Wishlist")]));

        Assert.Equal("true", response.Headers.TryGetValues("HX-Refresh", out var vals)
            ? string.Join("", vals)
            : null);
    }

    // ── Authenticated — POST /Favorites?handler=DeleteCategory ───────────────

    [Fact]
    public async Task FavoritesDeleteCategory_Authenticated_Returns200()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.PostAsync(
            "/Favorites?handler=DeleteCategory&categoryId=1",
            new StringContent(string.Empty));

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FavoritesDeleteCategory_Authenticated_ReturnsEmptyBody()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.PostAsync(
            "/Favorites?handler=DeleteCategory&categoryId=1",
            new StringContent(string.Empty));

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(string.Empty, body);
    }

    // ── Authenticated — GET /Favorites?handler=CategoryManga ─────────────────

    [Fact]
    public async Task FavoritesCategoryManga_Authenticated_Returns200()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "Test Manga 1");
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=CategoryManga&categoryId=1&categoryName=Reading");

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FavoritesCategoryManga_Authenticated_ShowsMangaInGrid()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "Dragon Ball Z");
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=CategoryManga&categoryId=1&categoryName=Reading");
        var doc = await ParseHtml(response);

        var cards = doc.QuerySelectorAll(".manga-card");
        Assert.True(cards.Length > 0, "Expected manga cards in the grid.");
    }

    [Fact]
    public async Task FavoritesCategoryManga_Authenticated_MangaCard_HasRemoveButton()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1);
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=CategoryManga&categoryId=1&categoryName=Reading");
        var doc = await ParseHtml(response);

        var removeBtn = doc.QuerySelectorAll("[hx-post*='RemoveManga']").FirstOrDefault();
        Assert.NotNull(removeBtn);
    }

    [Fact]
    public async Task FavoritesCategoryManga_Authenticated_EmptyCategory_ShowsEmptyMessage()
    {
        _factory.MockHandler.FavoriteCategories = [new(1, "Reading")];
        _factory.MockHandler.MyFavorites = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Favorites?handler=CategoryManga&categoryId=1&categoryName=Reading");
        var doc = await ParseHtml(response);

        Assert.Contains("No manga in this category", doc.DocumentElement.TextContent);
    }

    // ── Library card: fav button visibility ──────────────────────────────────

    [Fact]
    public async Task LibraryCard_Unauthenticated_HasNoFavButton()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='fav-button']");
        Assert.Null(favBtn);
    }

    [Fact]
    public async Task LibraryCard_Authenticated_HasFavButton()
    {
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='fav-button']");
        Assert.NotNull(favBtn);
    }

    [Fact]
    public async Task LibraryCard_Authenticated_FavButton_CallsOpenFavModal()
    {
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='fav-button']");
        Assert.NotNull(favBtn);
        Assert.Contains("openFavModal", favBtn!.GetAttribute("onclick") ?? "");
    }

    // ── Detail page: fav button visibility ───────────────────────────────────

    [Fact]
    public async Task DetailPage_Unauthenticated_HasNoFavButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='detail-fav-button']");
        Assert.Null(favBtn);
    }

    [Fact]
    public async Task DetailPage_Authenticated_NotFavorited_ShowsAddToFavoritesButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "My Manga");
        _factory.MockHandler.MyFavorites = [];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='detail-fav-button']");
        Assert.NotNull(favBtn);
        Assert.Contains("Add to Favorites", favBtn!.TextContent);
    }

    [Fact]
    public async Task DetailPage_Authenticated_Favorited_ShowsFavoritedButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "My Manga");
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='detail-fav-button']");
        Assert.NotNull(favBtn);
        Assert.Contains("Favorited", favBtn!.TextContent);
    }

    [Fact]
    public async Task DetailPage_Authenticated_FavButton_HasBtnErrorClass_WhenFavorited()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1);
        _factory.MockHandler.MyFavorites = [(1, "Reading")];
        var client = await CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var favBtn = doc.QuerySelector("[data-testid='detail-fav-button']");
        Assert.NotNull(favBtn);
        Assert.Contains("btn-error", favBtn!.ClassName ?? "");
    }

    // ── Layout: fav-modal present ─────────────────────────────────────────────

    [Fact]
    public async Task Layout_HasFavModalDialog()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var modal = doc.QuerySelector("dialog#fav-modal");
        Assert.NotNull(modal);
    }

    [Fact]
    public async Task Layout_FavModal_HasContentContainer()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var content = doc.QuerySelector("#fav-modal-content");
        Assert.NotNull(content);
    }

    [Fact]
    public async Task Layout_HasOpenFavModalFunction()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("openFavModal", html);
    }

    // ── Reader page: fav-modal present (Layout = null, inline dialog) ─────────

    [Fact]
    public async Task ReaderPage_HasFavModalDialog()
    {
        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var modal = doc.QuerySelector("dialog#fav-modal");
        Assert.NotNull(modal);
    }

    [Fact]
    public async Task ReaderPage_HasOpenFavModalFunction()
    {
        var response = await _client.GetAsync("/Read/1/1");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("openFavModal", html);
    }
}
