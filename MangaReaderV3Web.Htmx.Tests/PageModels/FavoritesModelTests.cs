using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Pages;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace MangaReaderV3Web.Htmx.Tests.PageModels;

public class FavoritesModelTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private static TestSession AuthSession()
    {
        var s = new TestSession();
        s.SetString("JwtToken", "test-token");
        return s;
    }

    private FavoritesModel CreateModel(TestSession? session = null)
    {
        var favApi = PageModelTestHelper.CreateFavoritesApiClient(_handler, session);
        return new FavoritesModel(favApi);
    }

    // ── OnGetAsync ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnGetAsync_RedirectsToLogin_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Login", redirect.PageName);
    }

    [Fact]
    public async Task OnGetAsync_ReturnsPage_WhenAuthenticated()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
    }

    [Fact]
    public async Task OnGetAsync_LoadsCategoriesFromApi()
    {
        _handler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync();

        Assert.Equal(2, model.Categories.Count);
        Assert.Equal("Reading", model.Categories[0].Name);
        Assert.Equal("Completed", model.Categories[1].Name);
    }

    [Fact]
    public async Task OnGetAsync_SetsEmptyCategories_WhenNoneExist()
    {
        _handler.FavoriteCategories = [];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync();

        Assert.Empty(model.Categories);
    }

    // ── OnGetModalAsync ────────────────────────────────────────────────────────

    [Fact]
    public async Task OnGetModalAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetModalAsync(mangaId: 1);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnGetModalAsync_ReturnsPartialView_WhenAuthenticated()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetModalAsync(mangaId: 1);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_FavModalPartial", partial.ViewName);
    }

    [Fact]
    public async Task OnGetModalAsync_SetsInCategories_BasedOnCurrentManga()
    {
        _handler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        _handler.MyFavorites = [(5, "Reading")]; // manga 5 is in Reading only
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetModalAsync(mangaId: 5);

        var partial = Assert.IsType<PartialViewResult>(result);
        var inCats = Assert.IsType<HashSet<string>>(partial.ViewData!["InCategories"]);
        Assert.Contains("Reading", inCats);
        Assert.DoesNotContain("Completed", inCats);
    }

    [Fact]
    public async Task OnGetModalAsync_SetsAllCategories_InViewData()
    {
        _handler.FavoriteCategories = [new(1, "Reading"), new(2, "Completed")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetModalAsync(mangaId: 1);

        var partial = Assert.IsType<PartialViewResult>(result);
        var cats = Assert.IsType<List<FavoriteCategoryDto>>(partial.ViewData!["Categories"]);
        Assert.Equal(2, cats.Count);
    }

    [Fact]
    public async Task OnGetModalAsync_SetsMangaIdInViewData()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetModalAsync(mangaId: 42);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal(42, partial.ViewData!["MangaId"]);
    }

    // ── OnPostToggleAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task OnPostToggleAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnPostToggleAsync(1, "Reading", add: true);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnPostToggleAsync_CallsAdd_WhenAddIsTrue()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostToggleAsync(mangaId: 7, categoryName: "Reading", add: true);

        Assert.NotNull(_handler.LastAddedFavorite);
        Assert.Equal(7, _handler.LastAddedFavorite!.Value.MangaId);
        Assert.Equal("Reading", _handler.LastAddedFavorite.Value.CategoryName);
    }

    [Fact]
    public async Task OnPostToggleAsync_CallsRemove_WhenAddIsFalse()
    {
        _handler.MyFavorites = [(7, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostToggleAsync(mangaId: 7, categoryName: "Reading", add: false);

        Assert.NotNull(_handler.LastRemovedFavorite);
        Assert.Equal(7, _handler.LastRemovedFavorite!.Value.MangaId);
        Assert.Equal("Reading", _handler.LastRemovedFavorite.Value.CategoryName);
    }

    [Fact]
    public async Task OnPostToggleAsync_ReturnsUpdatedModalPartial()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnPostToggleAsync(1, "Reading", add: true);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_FavModalPartial", partial.ViewName);
    }

    // ── OnPostCreateModalCategoryAsync ─────────────────────────────────────────

    [Fact]
    public async Task OnPostCreateModalCategoryAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnPostCreateModalCategoryAsync(1, "New Cat");

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnPostCreateModalCategoryAsync_CreatesAndAddsToCategory()
    {
        _handler.FavoriteCategories = [];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostCreateModalCategoryAsync(mangaId: 3, newCategoryName: "Wishlist");

        Assert.Equal("Wishlist", _handler.LastCreatedCategoryName);
        Assert.NotNull(_handler.LastAddedFavorite);
        Assert.Equal(3, _handler.LastAddedFavorite!.Value.MangaId);
        Assert.Equal("Wishlist", _handler.LastAddedFavorite.Value.CategoryName);
    }

    [Fact]
    public async Task OnPostCreateModalCategoryAsync_SkipsCreate_WhenNameIsBlank()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostCreateModalCategoryAsync(1, "   ");

        Assert.Null(_handler.LastCreatedCategoryName);
        Assert.Null(_handler.LastAddedFavorite);
    }

    [Fact]
    public async Task OnPostCreateModalCategoryAsync_ReturnsModalPartial()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnPostCreateModalCategoryAsync(1, "New");

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_FavModalPartial", partial.ViewName);
    }

    // ── OnPostCreatePageCategoryAsync ──────────────────────────────────────────

    [Fact]
    public async Task OnPostCreatePageCategoryAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnPostCreatePageCategoryAsync("New Cat");

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnPostCreatePageCategoryAsync_CreatesCategory()
    {
        _handler.FavoriteCategories = [];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostCreatePageCategoryAsync("Completed");

        Assert.Equal("Completed", _handler.LastCreatedCategoryName);
    }

    [Fact]
    public async Task OnPostCreatePageCategoryAsync_SetsHxRefreshHeader()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostCreatePageCategoryAsync("New");

        Assert.Equal("true", model.HttpContext.Response.Headers["HX-Refresh"].ToString());
    }

    [Fact]
    public async Task OnPostCreatePageCategoryAsync_SkipsCreate_WhenNameIsBlank()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostCreatePageCategoryAsync("  ");

        Assert.Null(_handler.LastCreatedCategoryName);
    }

    // ── OnPostDeleteCategoryAsync ──────────────────────────────────────────────

    [Fact]
    public async Task OnPostDeleteCategoryAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnPostDeleteCategoryAsync(1);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnPostDeleteCategoryAsync_CallsDeleteWithCorrectId()
    {
        _handler.FavoriteCategories = [new(7, "ToDelete")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostDeleteCategoryAsync(7);

        Assert.Equal(7, _handler.LastDeletedCategoryId);
    }

    [Fact]
    public async Task OnPostDeleteCategoryAsync_ReturnsEmptyContent_ForHtmxOuter()
    {
        _handler.FavoriteCategories = [new(1, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnPostDeleteCategoryAsync(1);

        var content = Assert.IsType<ContentResult>(result);
        Assert.Equal(string.Empty, content.Content);
    }

    // ── OnGetCategoryMangaAsync ────────────────────────────────────────────────

    [Fact]
    public async Task OnGetCategoryMangaAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetCategoryMangaAsync(1, "Reading");

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnGetCategoryMangaAsync_ReturnsMangaPartial()
    {
        _handler.FavoriteCategories = [new(1, "Reading")];
        _handler.MyFavorites = [(1, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetCategoryMangaAsync(1, "Reading");

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_FavCategoryMangaPartial", partial.ViewName);
    }

    [Fact]
    public async Task OnGetCategoryMangaAsync_SetsMangaInViewData()
    {
        _handler.FavoriteCategories = [new(1, "Reading")];
        _handler.MyFavorites = [(1, "Reading"), (2, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetCategoryMangaAsync(1, "Reading");

        var partial = Assert.IsType<PartialViewResult>(result);
        var manga = Assert.IsType<List<MangaDto>>(partial.ViewData!["Manga"]);
        Assert.Equal(2, manga.Count);
    }

    [Fact]
    public async Task OnGetCategoryMangaAsync_SetsCategoryIdAndNameInViewData()
    {
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnGetCategoryMangaAsync(categoryId: 5, categoryName: "Reading");

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal(5, partial.ViewData!["CategoryId"]);
        Assert.Equal("Reading", partial.ViewData["CategoryName"]);
    }

    // ── OnPostRemoveMangaAsync ─────────────────────────────────────────────────

    [Fact]
    public async Task OnPostRemoveMangaAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnPostRemoveMangaAsync(1, "Reading", 1);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnPostRemoveMangaAsync_RemovesMangaFromCategory()
    {
        _handler.MyFavorites = [(1, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnPostRemoveMangaAsync(mangaId: 1, categoryName: "Reading", categoryId: 1);

        Assert.NotNull(_handler.LastRemovedFavorite);
        Assert.Equal(1, _handler.LastRemovedFavorite!.Value.MangaId);
        Assert.Equal("Reading", _handler.LastRemovedFavorite.Value.CategoryName);
    }

    [Fact]
    public async Task OnPostRemoveMangaAsync_ReturnsUpdatedMangaPartial()
    {
        _handler.FavoriteCategories = [new(1, "Reading")];
        _handler.MyFavorites = [(1, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        var result = await model.OnPostRemoveMangaAsync(mangaId: 1, categoryName: "Reading", categoryId: 1);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("Manga/_FavCategoryMangaPartial", partial.ViewName);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
