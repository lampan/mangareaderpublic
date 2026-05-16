using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Htmx.Services;
using Moq;

namespace MangaReaderV3Web.Htmx.Tests.Helpers;

public static class PageModelTestHelper
{
    public static void SetupPageContext(
        PageModel pageModel,
        bool isHtmxRequest = false,
        TestSession? session = null)
    {
        session ??= new TestSession();
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService, NoopAuthenticationService>();
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        httpContext.Features.Set<ISessionFeature>(new TestSessionFeature(session));

        if (isHtmxRequest)
            httpContext.Request.Headers["HX-Request"] = "true";

        var modelState = new ModelStateDictionary();
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new PageActionDescriptor(),
            modelState);

        pageModel.PageContext = new PageContext(actionContext)
        {
            ViewData = new ViewDataDictionary(
                new EmptyModelMetadataProvider(), modelState)
        };
    }

    public static MangaApiClient CreateMangaApiClient(MockApiHandler handler, TestSession? session = null)
    {
        var factory = new Mock<IHttpClientFactory>();
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://test-api") };
        factory.Setup(f => f.CreateClient("MangaApi")).Returns(client);

        session ??= new TestSession();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<ISessionFeature>(new TestSessionFeature(session));

        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(httpContext);

        var mangaClient = new MangaClient(client) { BaseUrl = client.BaseAddress!.ToString(), HttpClient = client };
        var readingProgressClient = new ReadingProgressClient(client) { BaseUrl = client.BaseAddress!.ToString(), HttpClient = client };
        var chapterGroupClient = new ChapterGroupClient(client) { BaseUrl = client.BaseAddress!.ToString(), HttpClient = client };

        return new MangaApiClient(
            mangaClient,
            readingProgressClient,
            chapterGroupClient,
            accessor.Object,
            new BrowserApiUrlBuilder("/api"));
    }

    public static FavoritesApiClient CreateFavoritesApiClient(MockApiHandler handler, TestSession? session = null)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://test-api") };
        var favoritesClient = new FavoritesClient(client)
        {
            BaseUrl = "http://test-api",
            HttpClient = client
        };

        session ??= new TestSession();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<ISessionFeature>(new TestSessionFeature(session));

        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(httpContext);

        return new FavoritesApiClient(favoritesClient, accessor.Object);
    }

    public static AuthApiClient CreateAuthApiClient(MockApiHandler handler)
    {
        var factory = new Mock<IHttpClientFactory>();
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://test-api") };
        factory.Setup(f => f.CreateClient("MangaApi")).Returns(client);

        var authClient = new AuthClient(client) { BaseUrl = client.BaseAddress!.ToString(), HttpClient = client };
        return new AuthApiClient(authClient);
    }

    private sealed class TestSessionFeature(ISession session) : ISessionFeature
    {
        public ISession Session { get; set; } = session;
    }

    /// <summary>No-op auth service so SignInAsync/SignOutAsync calls in page handlers don't NRE.</summary>
    private sealed class NoopAuthenticationService : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.NoResult());

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignInAsync(HttpContext context, string? scheme, System.Security.Claims.ClaimsPrincipal principal, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;
    }
}
