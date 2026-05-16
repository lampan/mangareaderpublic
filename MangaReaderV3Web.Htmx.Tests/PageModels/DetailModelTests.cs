using MangaReaderV3Web.Htmx.Pages.Manga;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Tests.PageModels;

public class DetailModelTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private static TestSession AuthSession()
    {
        var s = new TestSession();
        s.SetString("JwtToken", "test-token");
        return s;
    }

    private DetailModel CreateModel(TestSession? session = null)
    {
        var apiClient = PageModelTestHelper.CreateMangaApiClient(_handler, session);
        var favApi = PageModelTestHelper.CreateFavoritesApiClient(_handler, session);
        return new DetailModel(apiClient, favApi);
    }

    [Fact]
    public async Task OnGetAsync_SetsMangaFromApi()
    {
        _handler.MangaById[1] = TestData.CreateManga(1, "My Manga", totalPages: 42);
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(1);

        Assert.NotNull(model.Manga);
        Assert.Equal("My Manga", model.Manga.Title);
        Assert.Equal(42, model.Manga.TotalPages);
    }

    [Fact]
    public async Task OnGetAsync_MangaIsNull_WhenNotFound()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(999);

        Assert.Null(model.Manga);
    }

    [Fact]
    public async Task OnGetAsync_ReturnsPageResult()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGetAsync(1);

        Assert.IsType<PageResult>(result);
    }

    [Fact]
    public async Task OnGetAsync_IncludesTags()
    {
        _handler.MangaById[1] = TestData.CreateManga(1, tagCount: 5);
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(1);

        Assert.Equal(5, model.Manga!.MangaTags.Count);
    }

    [Fact]
    public async Task OnGetAsync_IncludesAuthors()
    {
        _handler.MangaById[1] = TestData.CreateManga(1, authorCount: 2);
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(1);

        Assert.Equal(2, model.Manga!.MangaAuthors.Count);
    }

    [Fact]
    public async Task OnGetAsync_IncludesCategory()
    {
        _handler.MangaById[1] = TestData.CreateManga(1, categoryName: "Action", categoryId: 5);
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(1);

        Assert.NotNull(model.Manga!.Category);
        Assert.Equal("Action", model.Manga.Category.CategoryName);
    }

    [Fact]
    public async Task OnGetAsync_IsFavorited_FalseWhenNotLoggedIn()
    {
        _handler.MyFavorites = [(1, "Reading")];
        var model = CreateModel(); // no session = not logged in
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(1);

        Assert.False(model.IsFavorited);
    }

    [Fact]
    public async Task OnGetAsync_IsFavorited_TrueWhenMangaIsInFavorites()
    {
        _handler.MyFavorites = [(1, "Reading")];
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync(1);

        Assert.True(model.IsFavorited);
    }

    [Fact]
    public async Task OnGetAsync_IsFavorited_FalseWhenMangaNotInFavorites()
    {
        _handler.MyFavorites = [(2, "Reading")]; // manga 2 favorited, not manga 1
        var session = AuthSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync(1);

        Assert.False(model.IsFavorited);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
