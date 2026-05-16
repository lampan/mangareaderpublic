using MangaReaderV3Web.Htmx.Pages;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Tests.PageModels;

public class LoginModelTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    private LoginModel CreateModel()
    {
        var authClient = PageModelTestHelper.CreateAuthApiClient(_handler);
        return new LoginModel(authClient);
    }

    [Fact]
    public async Task OnPostAsync_SuccessfulLogin_StoresTokenInSession()
    {
        _handler.LoginShouldSucceed = true;
        var model = CreateModel();
        var session = new TestSession();
        PageModelTestHelper.SetupPageContext(model, session: session);
        model.Username = "testuser";
        model.Password = "testpass";

        await model.OnPostAsync();

        Assert.Equal("test-jwt-token", session.GetString("JwtToken"));
        Assert.Equal("testuser", session.GetString("Username"));
    }

    [Fact]
    public async Task OnPostAsync_SuccessfulLogin_RedirectsToMangaIndex()
    {
        _handler.LoginShouldSucceed = true;
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);
        model.Username = "testuser";
        model.Password = "testpass";

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Manga/Index", redirect.PageName);
    }

    [Fact]
    public async Task OnPostAsync_FailedLogin_SetsErrorMessage()
    {
        _handler.LoginShouldSucceed = false;
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);
        model.Username = "bad";
        model.Password = "creds";

        await model.OnPostAsync();

        Assert.NotNull(model.ErrorMessage);
        Assert.Contains("Invalid", model.ErrorMessage);
    }

    [Fact]
    public async Task OnPostAsync_FailedLogin_ReturnsPageResult()
    {
        _handler.LoginShouldSucceed = false;
        var model = CreateModel();
        PageModelTestHelper.SetupPageContext(model);
        model.Username = "bad";
        model.Password = "creds";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
    }

    [Fact]
    public async Task OnPostAsync_FailedLogin_DoesNotStoreToken()
    {
        _handler.LoginShouldSucceed = false;
        var model = CreateModel();
        var session = new TestSession();
        PageModelTestHelper.SetupPageContext(model, session: session);
        model.Username = "bad";
        model.Password = "creds";

        await model.OnPostAsync();

        Assert.Null(session.GetString("JwtToken"));
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}

public class LogoutModelTests
{
    [Fact]
    public async Task OnGet_ClearsSession()
    {
        var model = new LogoutModel();
        var session = new TestSession();
        session.SetString("JwtToken", "some-token");
        session.SetString("Username", "testuser");
        PageModelTestHelper.SetupPageContext(model, session: session);

        await model.OnGet();

        Assert.Null(session.GetString("JwtToken"));
        Assert.Null(session.GetString("Username"));
    }

    [Fact]
    public async Task OnGet_ReturnsLogoutPage_ForLocalStorageCleanup()
    {
        // Logout no longer 302s directly to /Login — it renders a small page so inline
        // JS can wipe localStorage state (saved manga-list filters, etc.) tied to the
        // previous user before the browser navigates to /Login.
        var model = new LogoutModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = await model.OnGet();

        Assert.IsType<PageResult>(result);
    }
}

public class IndexRedirectTests
{
    [Fact]
    public void OnGet_RedirectsToMangaIndex()
    {
        var model = new MangaReaderV3Web.Htmx.Pages.IndexModel();
        PageModelTestHelper.SetupPageContext(model);

        var result = model.OnGet();

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Manga/Index", redirect.PageName);
    }
}
