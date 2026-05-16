using AngleSharp;
using AngleSharp.Dom;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class ProgressPageTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ProgressPageTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private static async Task<IDocument> ParseHtml(HttpResponseMessage response)
    {
        var html = await response.Content.ReadAsStringAsync();
        var context = BrowsingContext.New(Configuration.Default);
        return await context.OpenAsync(req => req.Content(html));
    }

    [Fact]
    public async Task ProgressPage_Unauthenticated_ShowsLoginPrompt()
    {
        var response = await _client.GetAsync("/Progress");
        var doc = await ParseHtml(response);

        var text = doc.DocumentElement.TextContent;
        Assert.Contains("Sign in to view progress", text);
    }

    [Fact]
    public async Task ProgressPage_AfterLogin_ShowsProgressCards()
    {
        var loginGet = await _client.GetAsync("/Login");
        loginGet.EnsureSuccessStatusCode();
        var loginDoc = await ParseHtml(loginGet);
        var token = loginDoc.QuerySelector("input[name='__RequestVerificationToken']")?.GetAttribute("value");
        Assert.False(string.IsNullOrWhiteSpace(token));

        var form = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("__RequestVerificationToken", token!),
            new KeyValuePair<string, string>("Username", "tester"),
            new KeyValuePair<string, string>("Password", "password")
        ]);
        var loginResponse = await _client.PostAsync("/Login", form);
        loginResponse.EnsureSuccessStatusCode();

        var response = await _client.GetAsync("/Progress");
        var doc = await ParseHtml(response);

        var cards = doc.QuerySelectorAll(".card");
        Assert.True(cards.Length > 0, "Expected progress cards to be rendered.");
        Assert.Contains("Resume", doc.DocumentElement.TextContent);
    }
}
