using MangaReaderV3Web.Htmx.Pages;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.PageModels;

public class ProgressModelTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private ProgressModel CreateModel(TestSession? session = null)
    {
        var apiClient = PageModelTestHelper.CreateMangaApiClient(_handler, session);
        return new ProgressModel(apiClient);
    }

    [Fact]
    public async Task OnGetAsync_DoesNotLoadProgress_WhenUnauthenticated()
    {
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);

        await model.OnGetAsync();

        Assert.False(model.IsAuthenticated);
        Assert.Empty(model.Items);
    }

    [Fact]
    public async Task OnGetAsync_LoadsProgress_WhenAuthenticated()
    {
        var session = new TestSession();
        session.SetString("JwtToken", "token");

        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync();

        Assert.True(model.IsAuthenticated);
        Assert.NotEmpty(model.Items);
    }

    [Fact]
    public async Task OnGetAsync_SortsNewestFirst()
    {
        var session = new TestSession();
        session.SetString("JwtToken", "token");

        _handler.ReadingProgressResult =
        [
            new MangaReaderV3Web.Htmx.Models.ReadingProgressDto
            {
                MangaId = 1,
                MangaTitle = "Older",
                CurrentPage = 1,
                TotalPages = 10,
                LastReadAt = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero)
            },
            new MangaReaderV3Web.Htmx.Models.ReadingProgressDto
            {
                MangaId = 2,
                MangaTitle = "Newer",
                CurrentPage = 1,
                TotalPages = 10,
                LastReadAt = new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero)
            }
        ];

        var model = CreateModel(session);
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGetAsync();

        Assert.Equal(2, model.Items[0].MangaId);
        Assert.Equal(1, model.Items[1].MangaId);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
