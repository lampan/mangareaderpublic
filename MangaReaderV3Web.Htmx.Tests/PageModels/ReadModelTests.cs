using MangaReaderV3Web.Htmx.Pages;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderV3Web.Htmx.Tests.PageModels;

public class ReadModelTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private static TestSession AuthenticatedSession()
    {
        var session = new TestSession();
        session.SetString("JwtToken", "test-token");
        return session;
    }

    private ReadModel CreateModel(TestSession? session = null)
    {
        var apiClient = PageModelTestHelper.CreateMangaApiClient(_handler, session);
        var favApi = PageModelTestHelper.CreateFavoritesApiClient(_handler, session);
        return new ReadModel(apiClient, favApi);
    }

    [Fact]
    public async Task OnPostSyncProgressAsync_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnPostSyncProgressAsync(id: 1, pageNum: 1);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnPostSyncProgressAsync_ReturnsBadRequest_WhenBodyMissing()
    {
        var model = CreateModel(AuthenticatedSession());
        PageModelTestHelper.SetupPageContext(model, session: AuthenticatedSession());

        var result = await model.OnPostSyncProgressAsync(id: 1, pageNum: 1);

        Assert.IsType<BadRequestResult>(result);
    }

    [Fact]
    public async Task OnPostSyncProgressAsync_ForwardsUpdate_WhenAuthenticated()
    {
        var session = AuthenticatedSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        model.Request.ContentType = "application/json";
        model.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            """{"currentPage":9,"sessionDurationSeconds":10}"""));

        var result = await model.OnPostSyncProgressAsync(id: 1, pageNum: 1);

        Assert.IsType<OkResult>(result);
        Assert.NotNull(_handler.LastUpdateProgressRequest);
        Assert.Equal(9, _handler.LastUpdateProgressRequest!.CurrentPage);
        Assert.Equal(10, _handler.LastUpdateProgressRequest.SessionDurationSeconds);
    }

    [Fact]
    public async Task OnPutSyncProgressAsync_ForwardsUpdate_WhenAuthenticated()
    {
        var session = AuthenticatedSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        model.Request.ContentType = "application/json";
        model.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            """{"currentPage":11,"sessionDurationSeconds":12}"""));

        var result = await model.OnPutSyncProgressAsync(id: 1, pageNum: 1);

        Assert.IsType<OkResult>(result);
        Assert.NotNull(_handler.LastUpdateProgressRequest);
        Assert.Equal(11, _handler.LastUpdateProgressRequest!.CurrentPage);
        Assert.Equal(12, _handler.LastUpdateProgressRequest.SessionDurationSeconds);
    }

    [Fact]
    public async Task OnPostSyncProgressAsync_ReturnsUnauthorized_WhenApiUpdateFails()
    {
        _handler.UpdateReadingProgressShouldSucceed = false;

        var session = AuthenticatedSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        model.Request.ContentType = "application/json";
        model.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            """{"currentPage":9,"sessionDurationSeconds":10}"""));

        var result = await model.OnPostSyncProgressAsync(id: 1, pageNum: 1);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task OnGetAsync_IsFavorited_FalseWhenNotLoggedIn()
    {
        _handler.MyFavorites = [(1, "Reading")];
        var model = CreateModel(); // no session
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync(id: 1, pageNum: 1);

        Assert.False(model.IsFavorited);
    }

    [Fact]
    public async Task OnGetAsync_IsFavorited_TrueWhenMangaIsFavorited()
    {
        _handler.MyFavorites = [(1, "Reading")];
        var session = AuthenticatedSession();
        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync(id: 1, pageNum: 1);

        Assert.True(model.IsFavorited);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
