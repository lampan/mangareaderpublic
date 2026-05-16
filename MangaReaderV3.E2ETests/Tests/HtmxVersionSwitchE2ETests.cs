using MangaReaderV3.E2ETests.Fixtures;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

[TestFixture]
[Category("E2E")]
public class HtmxVersionSwitchE2ETests : PlaywrightFixture
{
    protected override Task PerformAutoLoginAsync() => LoginAsAdminAllFrontendsAsync();

    private string _mangaId = string.Empty;

    [SetUp]
    public new async Task SetupAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var mangaDto = new
        {
            title = $"HTMX Switch Test {unique}",
            description = "Version switch route normalization test",
            path = $"/app/htmxswitch/{unique}",
            dateAdded = DateTimeOffset.UtcNow,
            dateUpdated = DateTimeOffset.UtcNow,
            totalPages = 3
        };

        var resp = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
        Assert.That(resp.Ok, Is.True, $"Failed to create switch test manga. Status: {resp.Status}");

        var json = await resp.JsonAsync();
        Assert.That(json.HasValue, Is.True, "Create manga response was empty.");
        Assert.That(json.Value.TryGetProperty("mangaId", out var idProp), Is.True, "Create manga response missing mangaId.");
        _mangaId = idProp.ToString();
    }

    [Test]
    public async Task Htmx_SwitchMenu_FromLegacyDetailPath_ShouldNavigateToCanonicalNewDetailPath()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/Manga/Detail/{_mangaId}");
        await Page.WaitForLoadStateAsync(Microsoft.Playwright.LoadState.NetworkIdle);

        await Page.Locator(".navbar .dropdown [role='button']").ClickAsync();
        await Page.Locator(".dropdown-content a:has-text('New (Blazor Web)')").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/new/manga/{_mangaId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Htmx_SwitchMenu_FromLegacyDetailPath_ShouldNavigateToCanonicalClassicDetailPath()
    {
        await Page.GotoAsync($"{GatewayUrl}/htmx/Manga/Detail/{_mangaId}");
        await Page.WaitForLoadStateAsync(Microsoft.Playwright.LoadState.NetworkIdle);

        await Page.Locator(".navbar .dropdown [role='button']").ClickAsync();
        await Page.Locator(".dropdown-content a:has-text('Classic (Blazor WASM)')").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/manga/{_mangaId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task Classic_SwitchMenu_FromCanonicalDetailPath_ShouldNavigateToHtmxDetailPath()
    {
        await Page.GotoAsync($"{GatewayUrl}/manga/{_mangaId}");
        await Page.WaitForLoadStateAsync(Microsoft.Playwright.LoadState.NetworkIdle);

        await Page.GetByTestId("switch-version-menu").ClickAsync();
        var item = Page.GetByTestId("switch-to-htmx");
        await item.WaitForAsync(new() { State = Microsoft.Playwright.WaitForSelectorState.Visible, Timeout = 10000 });
        await item.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/manga/detail/{_mangaId}$"), new() { Timeout = 10000 });
    }

    [Test]
    public async Task New_SwitchMenu_FromCanonicalDetailPath_ShouldNavigateToHtmxDetailPath()
    {
        await Page.GotoAsync($"{GatewayUrl}/new/manga/{_mangaId}");
        await Page.WaitForLoadStateAsync(Microsoft.Playwright.LoadState.NetworkIdle);

        await Page.GetByTestId("switch-version-menu").ClickAsync();
        var item = Page.GetByTestId("switch-to-htmx");
        await item.WaitForAsync(new() { State = Microsoft.Playwright.WaitForSelectorState.Visible, Timeout = 10000 });
        await item.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($".*/htmx/manga/detail/{_mangaId}$"), new() { Timeout = 10000 });
    }
}
