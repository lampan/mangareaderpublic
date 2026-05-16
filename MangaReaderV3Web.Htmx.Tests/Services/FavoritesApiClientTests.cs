using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Services;

public class FavoritesApiClientTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private static TestSession AuthSession()
    {
        var s = new TestSession();
        s.SetString("JwtToken", "test-token");
        return s;
    }

    private MangaReaderV3Web.Htmx.Services.FavoritesApiClient CreateClient(TestSession? session = null) =>
        PageModelTestHelper.CreateFavoritesApiClient(_handler, session);

    // ── GetCategoriesAsync ─────────────────────────────────────────────────────

    [Fact]
    public async Task GetCategoriesAsync_ReturnsMappedCategories()
    {
        _handler.FavoriteCategories = [new(1, "Reading"), new(2, "Want to Read")];
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoriesAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal(1, result[0].FavoriteCategoryId);
        Assert.Equal("Reading", result[0].Name);
        Assert.Equal(2, result[1].FavoriteCategoryId);
        Assert.Equal("Want to Read", result[1].Name);
    }

    [Fact]
    public async Task GetCategoriesAsync_ReturnsEmpty_WhenApiReturnsUnauthorized()
    {
        _handler.FavoritesReturnUnauthorized = true;
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoriesAsync();

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetCategoriesAsync_ReturnsEmpty_WhenCategoriesListIsEmpty()
    {
        _handler.FavoriteCategories = [];
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoriesAsync();

        Assert.Empty(result);
    }

    // ── GetCategoryNamesForMangaAsync ─────────────────────────────────────────

    [Fact]
    public async Task GetCategoryNamesForMangaAsync_ReturnsNamesForSpecificManga()
    {
        _handler.MyFavorites = [(1, "Reading"), (1, "Favorites"), (2, "Reading")];
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoryNamesForMangaAsync(1);

        Assert.Equal(2, result.Count);
        Assert.Contains("Reading", result);
        Assert.Contains("Favorites", result);
    }

    [Fact]
    public async Task GetCategoryNamesForMangaAsync_ReturnsEmpty_WhenMangaHasNoFavorites()
    {
        _handler.MyFavorites = [(2, "Reading")];
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoryNamesForMangaAsync(1);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetCategoryNamesForMangaAsync_IsCaseInsensitive()
    {
        _handler.MyFavorites = [(1, "reading")];
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoryNamesForMangaAsync(1);

        Assert.Contains("Reading", result, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetCategoryNamesForMangaAsync_ReturnsEmpty_WhenUnauthorized()
    {
        _handler.FavoritesReturnUnauthorized = true;
        var client = CreateClient(AuthSession());

        var result = await client.GetCategoryNamesForMangaAsync(1);

        Assert.Empty(result);
    }

    // ── IsFavoritedAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task IsFavoritedAsync_ReturnsTrue_WhenMangaIsInAtLeastOneCategory()
    {
        _handler.MyFavorites = [(1, "Reading")];
        var client = CreateClient(AuthSession());

        var result = await client.IsFavoritedAsync(1);

        Assert.True(result);
    }

    [Fact]
    public async Task IsFavoritedAsync_ReturnsFalse_WhenMangaIsInNoCategories()
    {
        _handler.MyFavorites = [(2, "Reading")];
        var client = CreateClient(AuthSession());

        var result = await client.IsFavoritedAsync(1);

        Assert.False(result);
    }

    // ── GetMangaInCategoryAsync ────────────────────────────────────────────────

    [Fact]
    public async Task GetMangaInCategoryAsync_ReturnsMappedManga()
    {
        _handler.FavoriteCategories = [new(1, "Reading")];
        _handler.MyFavorites = [(1, "Reading"), (2, "Reading")];
        var client = CreateClient(AuthSession());

        var result = await client.GetMangaInCategoryAsync(1);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, m => m.MangaId == 1);
        Assert.Contains(result, m => m.MangaId == 2);
    }

    [Fact]
    public async Task GetMangaInCategoryAsync_ReturnsEmpty_WhenCategoryHasNoFavorites()
    {
        _handler.FavoriteCategories = [new(1, "Reading")];
        _handler.MyFavorites = []; // nothing favorited
        var client = CreateClient(AuthSession());

        var result = await client.GetMangaInCategoryAsync(1);

        Assert.Empty(result);
    }

    // ── AddAsync ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task AddAsync_CallsCorrectEndpointWithMangaIdAndCategoryName()
    {
        var client = CreateClient(AuthSession());

        await client.AddAsync(mangaId: 42, categoryName: "Reading");

        Assert.NotNull(_handler.LastAddedFavorite);
        Assert.Equal(42, _handler.LastAddedFavorite!.Value.MangaId);
        Assert.Equal("Reading", _handler.LastAddedFavorite.Value.CategoryName);
    }

    [Fact]
    public async Task AddAsync_UpdatesMyFavoritesInHandler()
    {
        var client = CreateClient(AuthSession());

        await client.AddAsync(mangaId: 5, categoryName: "Favorites");

        Assert.Contains((5, "Favorites"), _handler.MyFavorites);
    }

    // ── RemoveAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task RemoveAsync_CallsCorrectEndpointWithMangaIdAndCategoryName()
    {
        _handler.MyFavorites = [(10, "Reading")];
        var client = CreateClient(AuthSession());

        await client.RemoveAsync(mangaId: 10, categoryName: "Reading");

        Assert.NotNull(_handler.LastRemovedFavorite);
        Assert.Equal(10, _handler.LastRemovedFavorite!.Value.MangaId);
        Assert.Equal("Reading", _handler.LastRemovedFavorite.Value.CategoryName);
    }

    [Fact]
    public async Task RemoveAsync_RemovesEntryFromMyFavorites()
    {
        _handler.MyFavorites = [(10, "Reading")];
        var client = CreateClient(AuthSession());

        await client.RemoveAsync(mangaId: 10, categoryName: "Reading");

        Assert.DoesNotContain((10, "Reading"), _handler.MyFavorites);
    }

    // ── CreateCategoryAsync ────────────────────────────────────────────────────

    [Fact]
    public async Task CreateCategoryAsync_ReturnsMappedCategory()
    {
        _handler.FavoriteCategories = []; // starts empty
        var client = CreateClient(AuthSession());

        var result = await client.CreateCategoryAsync("New Category");

        Assert.NotNull(result);
        Assert.Equal("New Category", result!.Name);
        Assert.Equal("New Category", _handler.LastCreatedCategoryName);
    }

    [Fact]
    public async Task CreateCategoryAsync_AddsToFavoriteCategories()
    {
        _handler.FavoriteCategories = [];
        var client = CreateClient(AuthSession());

        await client.CreateCategoryAsync("Wishlist");

        Assert.Contains(_handler.FavoriteCategories, c => c.Name == "Wishlist");
    }

    // ── DeleteCategoryAsync ────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteCategoryAsync_CallsCorrectEndpointWithId()
    {
        _handler.FavoriteCategories = [new(3, "Old Category")];
        var client = CreateClient(AuthSession());

        await client.DeleteCategoryAsync(3);

        Assert.Equal(3, _handler.LastDeletedCategoryId);
    }

    [Fact]
    public async Task DeleteCategoryAsync_RemovesCategoryFromList()
    {
        _handler.FavoriteCategories = [new(3, "Old Category")];
        var client = CreateClient(AuthSession());

        await client.DeleteCategoryAsync(3);

        Assert.DoesNotContain(_handler.FavoriteCategories, c => c.FavoriteCategoryId == 3);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
