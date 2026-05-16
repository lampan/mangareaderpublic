using System.Net.Http.Headers;
using AngleSharp;
using AngleSharp.Dom;
using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

/// <summary>
/// Verifies tablet-performance optimizations:
///   - Long-lived Cache-Control on hashed static assets
///   - Response compression for HTML
///   - Preconnect hints for the Material Icons font CDN
///   - loading="lazy" on listing thumbnails
///   - fetchpriority="high" on the detail-page hero image
/// </summary>
public class PerformanceOptimizationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public PerformanceOptimizationTests(CustomWebApplicationFactory factory)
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

    // --- Cache-Control on static assets ---

    [Fact]
    public async Task StaticAsset_WithVersionHash_HasImmutableCacheControl()
    {
        // Simulates what `asp-append-version="true"` produces: ?v=<hash>
        var response = await _client.GetAsync("/css/site-overrides.css?v=abc123");

        response.EnsureSuccessStatusCode();
        var cacheControl = response.Headers.CacheControl;
        Assert.NotNull(cacheControl);
        Assert.True(cacheControl!.Public, "Cache-Control should be public.");
        Assert.Equal(TimeSpan.FromDays(365), cacheControl.MaxAge);
        // The "immutable" directive isn't a typed property on CacheControlHeaderValue,
        // so we check the raw header value too.
        var raw = string.Join(",", response.Headers.GetValues("Cache-Control"));
        Assert.Contains("immutable", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StaticAsset_WithoutVersionHash_StillCacheable()
    {
        var response = await _client.GetAsync("/css/site-overrides.css");

        response.EnsureSuccessStatusCode();
        var cacheControl = response.Headers.CacheControl;
        Assert.NotNull(cacheControl);
        Assert.True(cacheControl!.Public, "Cache-Control should be public.");
        // Falls back to a short max-age (1h) when no version hash is present.
        Assert.True(cacheControl.MaxAge.HasValue, "Cache-Control should set a max-age fallback.");
        Assert.True(cacheControl.MaxAge!.Value <= TimeSpan.FromDays(1),
            "Without a version hash the max-age must be conservative.");
    }

    // --- Response compression ---

    [Fact]
    public async Task HtmlResponse_IsCompressed_WhenClientAcceptsGzip()
    {
        // CreateClient returns a client that does NOT auto-decompress, so the
        // Content-Encoding header is preserved for assertion.
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga");
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));

        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var encoding = response.Content.Headers.ContentEncoding;
        Assert.NotEmpty(encoding);
        Assert.Contains(encoding,
            e => e.Equals("gzip", StringComparison.OrdinalIgnoreCase) ||
                 e.Equals("br", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task HtmlResponse_NotCompressed_WhenClientDoesNotAcceptEncoding()
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga");
        // Explicitly no Accept-Encoding header.

        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    // --- Material Icons preconnect hints ---

    [Fact]
    public async Task Layout_HasPreconnectToFontsGoogleapis()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var preconnects = doc.QuerySelectorAll("link[rel='preconnect']");
        Assert.Contains(preconnects,
            l => (l.GetAttribute("href") ?? "").Contains("fonts.googleapis.com"));
    }

    [Fact]
    public async Task Layout_HasPreconnectToFontsGstatic_WithCrossorigin()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var gstatic = doc.QuerySelectorAll("link[rel='preconnect']")
            .FirstOrDefault(l => (l.GetAttribute("href") ?? "").Contains("fonts.gstatic.com"));
        Assert.NotNull(gstatic);
        // gstatic preconnect REQUIRES crossorigin to actually warm the TLS connection
        // for the font fetch — without it the preconnect is wasted.
        Assert.NotNull(gstatic!.GetAttribute("crossorigin"));
    }

    [Fact]
    public async Task Layout_MaterialIconsLink_UsesDisplaySwap()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        // display=swap lets fallback text render immediately while font loads,
        // so the page isn't blocked on the external font fetch on slow connections.
        Assert.Contains("Material+Icons", html);
        Assert.Contains("display=swap", html);
    }

    // --- loading="lazy" on listing thumbnails ---

    [Fact]
    public async Task MangaCard_Thumbnail_HasLoadingLazyAttribute()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var img = doc.QuerySelector(".manga-card img");
        Assert.NotNull(img);
        Assert.Equal("lazy", img!.GetAttribute("loading"));
    }

    // --- Logout flow wipes browser-side state ---

    [Fact]
    public async Task LogoutPage_ContainsLocalStorageCleanupScript()
    {
        // The auth lockdown means the browser cookie can outlive the in-memory session,
        // and the saved-filter state in localStorage can outlive both. Logout has to
        // wipe localStorage explicitly or the next user inherits the previous user's filters.
        var response = await _client.GetAsync("/Logout");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("localStorage.removeItem", html);
        Assert.Contains("htmx_manga_list_state_", html);
    }

    [Fact]
    public async Task MangaListPage_ScopesSavedStateKeyToCurrentUser()
    {
        // The legacy unscoped key (`htmx_manga_list_state_v1`) leaks between accounts.
        // The new key embeds the username so different users have isolated state.
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("htmx_manga_list_state_v2:", html);
        // Should also clean up the legacy unscoped key.
        Assert.Contains("localStorage.removeItem('htmx_manga_list_state_v1')", html);
    }

    // --- LCP boost on the detail-page hero image ---

    [Fact]
    public async Task DetailPage_HeroImage_HasFetchPriorityHigh()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "Dragon Ball Z");

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var hero = doc.QuerySelector("figure img");
        Assert.NotNull(hero);
        // Cover/hero is above-the-fold and the LCP candidate — must NOT be lazy
        // and SHOULD signal high priority to the browser's network scheduler.
        Assert.NotEqual("lazy", hero!.GetAttribute("loading"));
        Assert.Equal("high", hero.GetAttribute("fetchpriority"));
    }
}
