using AngleSharp;
using AngleSharp.Dom;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class ReaderPageTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public ReaderPageTests(CustomWebApplicationFactory factory)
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

    [Fact]
    public async Task ReaderPage_Returns200()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ReaderPage_HasNoLayout()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        // Reader page uses its own layout, no nav drawer
        var drawer = doc.QuerySelector(".drawer");
        Assert.Null(drawer);
    }

    [Fact]
    public async Task ReaderPage_HasReaderShell()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var shell = doc.QuerySelector(".reader-shell");
        Assert.NotNull(shell);
    }

    [Fact]
    public async Task ReaderPage_ShowsTitle()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "My Great Manga", totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var title = doc.QuerySelector(".reader-title");
        Assert.NotNull(title);
        Assert.Contains("My Great Manga", title.TextContent);
    }

    [Fact]
    public async Task ReaderPage_ShowsPageCounter()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/5");
        var doc = await ParseHtml(response);

        var counter = doc.QuerySelector("#reader-counter-top");
        Assert.NotNull(counter);
        Assert.Contains("5", counter.TextContent);
        Assert.Contains("25", counter.TextContent);
    }

    [Fact]
    public async Task ReaderPage_ShowsPageImage()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/3");
        var doc = await ParseHtml(response);

        var img = doc.QuerySelector("#reader-image");
        Assert.NotNull(img);
        Assert.Equal("/api/Manga/1/page/3", img.GetAttribute("src"));
    }

    // --- Navigation buttons ---

    [Fact]
    public async Task ReaderPage_HasBackButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var backIcon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "arrow_back");
        Assert.NotNull(backIcon);
        var link = backIcon!.ParentElement;
        Assert.Contains("/Manga/Detail/1", link!.GetAttribute("href")!);
    }

    [Fact]
    public async Task ReaderPage_HasHomeButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var homeIcon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "home");
        Assert.NotNull(homeIcon);
        var link = homeIcon!.ParentElement;
        Assert.Contains("/Manga", link!.GetAttribute("href")!);
    }

    [Fact]
    public async Task ReaderPage_HasDirectionToggle()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var dirBtn = doc.QuerySelector("#reader-direction-btn");
        Assert.NotNull(dirBtn);
    }

    // --- Click zones ---

    [Fact]
    public async Task ReaderPage_HasClickZones()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        Assert.NotNull(doc.QuerySelector("#zone-left"));
        Assert.NotNull(doc.QuerySelector("#zone-mid"));
        Assert.NotNull(doc.QuerySelector("#zone-right"));
    }

    [Fact]
    public async Task ReaderPage_ClickZones_HaveAriaLabels()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        Assert.Equal("Previous page", doc.QuerySelector("#zone-left")!.GetAttribute("aria-label"));
        Assert.Equal("Toggle UI", doc.QuerySelector("#zone-mid")!.GetAttribute("aria-label"));
        Assert.Equal("Next page", doc.QuerySelector("#zone-right")!.GetAttribute("aria-label"));
    }

    // --- Page slider ---

    [Fact]
    public async Task ReaderPage_HasPageSlider()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/5");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#reader-page-slider");
        Assert.NotNull(slider);
        Assert.Equal("range", slider.GetAttribute("type"));
        Assert.Equal("1", slider.GetAttribute("min"));
        Assert.Equal("25", slider.GetAttribute("max"));
        Assert.Equal("5", slider.GetAttribute("value"));
    }

    // --- Settings ---

    [Fact]
    public async Task ReaderPage_HasSettingsButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var settingsBtn = doc.QuerySelector("#reader-settings-btn");
        Assert.NotNull(settingsBtn);
    }

    [Fact]
    public async Task ReaderPage_HasSettingsModal()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var modal = doc.QuerySelector("#reader-settings");
        Assert.NotNull(modal);
    }

    [Fact]
    public async Task ReaderPage_SettingsModal_HasRtlToggle()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var rtlToggle = doc.QuerySelector("#setting-rtl");
        Assert.NotNull(rtlToggle);
    }

    [Fact]
    public async Task ReaderPage_SettingsModal_HasFitModeSelect()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var fitMode = doc.QuerySelector("#setting-fit-mode");
        Assert.NotNull(fitMode);
        var options = fitMode!.QuerySelectorAll("option");
        var values = options.Select(o => o.GetAttribute("value")).ToList();
        Assert.Contains("contain", values);
        Assert.Contains("fit-width", values);
        Assert.Contains("fit-height", values);
        Assert.Contains("original", values);
    }

    [Fact]
    public async Task ReaderPage_SettingsModal_HasBackgroundSelect()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var bgSelect = doc.QuerySelector("#setting-background");
        Assert.NotNull(bgSelect);
        var values = bgSelect!.QuerySelectorAll("option")
            .Select(o => o.GetAttribute("value")).ToList();
        Assert.Contains("black", values);
        Assert.Contains("theme", values);
        Assert.Contains("white", values);
    }

    [Fact]
    public async Task ReaderPage_SettingsModal_HasInvertZonesToggle()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var toggle = doc.QuerySelector("#setting-invert-zones");
        Assert.NotNull(toggle);
    }

    [Fact]
    public async Task ReaderPage_SettingsModal_HasWheelToggle()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var toggle = doc.QuerySelector("#setting-wheel-enable");
        Assert.NotNull(toggle);
    }

    [Fact]
    public async Task ReaderPage_SettingsModal_HasWheelThreshold()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var input = doc.QuerySelector("#setting-wheel-threshold");
        Assert.NotNull(input);
    }

    // --- Fullscreen button ---

    [Fact]
    public async Task ReaderPage_HasFullscreenButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var fsBtn = doc.QuerySelector("#reader-fullscreen-btn");
        Assert.NotNull(fsBtn);
    }

    // --- Bottom bar ---

    [Fact]
    public async Task ReaderPage_HasBottomBar()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var bottomBar = doc.QuerySelector("#reader-bottombar");
        Assert.NotNull(bottomBar);
    }

    [Fact]
    public async Task ReaderPage_BottomCounter()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/7");
        var doc = await ParseHtml(response);

        var counter = doc.QuerySelector("#reader-counter-bottom");
        Assert.NotNull(counter);
        Assert.Contains("7", counter.TextContent);
        Assert.Contains("25", counter.TextContent);
    }

    // --- Reader JS initialization ---

    [Fact]
    public async Task ReaderPage_InitializesReaderJs()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/5");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("htmxReader.init", html);
        Assert.Contains("mangaId: 1", html);
        Assert.Contains("page: 5", html);
        Assert.Contains("totalPages: 25", html);
    }

    [Fact]
    public async Task ReaderPage_IncludesReaderScript()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("htmx-reader.js", html);
    }

    [Fact]
    public async Task ReaderScript_DoesNotHardcodeHtmxBasePathForEscapeNavigation()
    {
        var response = await _client.GetAsync("/js/htmx-reader.js");
        response.EnsureSuccessStatusCode();
        var js = await response.Content.ReadAsStringAsync();

        Assert.Contains("detailsPathForCurrentHost", js, StringComparison.Ordinal);
        Assert.DoesNotContain("/htmx/manga/", js, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReaderScript_UsesForwardBiasedPrefetchWindow()
    {
        // Prefetch should be forward-biased (more pages ahead than behind) because
        // readers predominantly flip forward through pages.
        var response = await _client.GetAsync("/js/htmx-reader.js");
        response.EnsureSuccessStatusCode();
        var js = await response.Content.ReadAsStringAsync();

        Assert.Contains("forwardWindow", js, StringComparison.Ordinal);
        Assert.Contains("backWindow", js, StringComparison.Ordinal);
        Assert.DoesNotContain("const windowSize", js, StringComparison.Ordinal);
    }

    // --- Not found redirect ---

    [Fact]
    public async Task ReaderPage_NotFound_RedirectsToIndex()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/Read/999/1");

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Manga", response.Headers.Location!.ToString());
    }

    // --- Data-testid attributes ---

    [Fact]
    public async Task ReaderPage_HasDataTestIds()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 25);

        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        Assert.NotNull(doc.QuerySelector("[data-testid='reader-settings-btn']"));
        Assert.NotNull(doc.QuerySelector("[data-testid='reader-fullscreen-btn']"));
        Assert.NotNull(doc.QuerySelector("[data-testid='reader-direction-btn']"));
    }

    // --- Reader overlay layout (regression: bars must float over image, not shrink it) ---

    [Fact]
    public async Task ReaderPage_BarsUseAbsolutePositioning_NotFlexColumn()
    {
        // Regression: reader-shell was a flex column, so topbar + bottombar took layout
        // space and shrank the image. Fix: bars use position:absolute so they overlay.
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 10);
        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var css = doc.QuerySelector("style")?.TextContent ?? string.Empty;
        Assert.Contains("position: absolute", css);          // bars float over image
        Assert.DoesNotContain("flex-direction: column", css); // the bug that caused shrinking
    }

    [Fact]
    public async Task ReaderPage_CssUsesUiOpacityVariable()
    {
        // The bar background must reference --reader-ui-opacity so the JS can control it.
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 10);
        var response = await _client.GetAsync("/Read/1/1");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("--reader-ui-opacity", html);
    }

    [Fact]
    public async Task ReaderPage_SettingsDialog_HasUiOpacitySlider()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 10);
        var response = await _client.GetAsync("/Read/1/1");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#setting-ui-opacity");
        Assert.NotNull(slider);
        Assert.Equal("range", slider.GetAttribute("type"));
        Assert.Equal("20", slider.GetAttribute("min"));
        Assert.Equal("100", slider.GetAttribute("max"));
    }
}
