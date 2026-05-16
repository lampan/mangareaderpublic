using AngleSharp;
using AngleSharp.Dom;
using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class MangaDetailPageTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public MangaDetailPageTests(CustomWebApplicationFactory factory)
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
    public async Task DetailPage_Returns200()
    {
        var response = await _client.GetAsync("/Manga/Detail/1");
        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task DetailPage_ShowsTitle()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, "Dragon Ball Z");

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var title = doc.QuerySelectorAll("h1")
            .FirstOrDefault(h => h.TextContent.Contains("Dragon Ball Z"));
        Assert.NotNull(title);
    }

    [Fact]
    public async Task DetailPage_ShowsThumbnail()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var img = doc.QuerySelector("figure img");
        Assert.NotNull(img);
        Assert.Equal("/api/Manga/thumbnail/1", img.GetAttribute("src"));
    }

    [Fact]
    public async Task DetailPage_ShowsReadButton()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var readBtn = doc.QuerySelectorAll("a.btn-primary")
            .FirstOrDefault(a => a.TextContent.Contains("Read"));
        Assert.NotNull(readBtn);
        Assert.Contains("/Read/1/1", readBtn.GetAttribute("href")!);
    }

    [Fact]
    public async Task DetailPage_ShowsDescription()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, description: "An epic manga story");

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("An epic manga story", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsMetadata_Category()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, categoryName: "Action", categoryId: 1);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Category", doc.DocumentElement.TextContent);
        Assert.Contains("Action", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsMetadata_PageCount()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 42);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Pages", doc.DocumentElement.TextContent);
        Assert.Contains("42", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsMetadata_Rating()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, rating: 4);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);
        var text = doc.DocumentElement.TextContent;

        Assert.Contains("Rating", text);
        Assert.Contains("4", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DetailPage_ShowsMetadata_Views()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, viewCount: 150);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Views", doc.DocumentElement.TextContent);
        Assert.Contains("150", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsMetadata_Language()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, language: "Japanese");

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Language", doc.DocumentElement.TextContent);
        Assert.Contains("Japanese", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsTags()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, tagCount: 3);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Tags", doc.DocumentElement.TextContent);
        var badges = doc.QuerySelectorAll(".badge");
        var tagBadges = badges.Where(b => b.TextContent.Trim().StartsWith("Tag", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, tagBadges.Count);
    }

    [Fact]
    public async Task DetailPage_ShowsAuthors()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, authorCount: 2);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Authors", doc.DocumentElement.TextContent);
        Assert.Contains("Author1", doc.DocumentElement.TextContent);
        Assert.Contains("Author2", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsArtists()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, artistCount: 2);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        Assert.Contains("Artists", doc.DocumentElement.TextContent);
        Assert.Contains("Artist1", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_ShowsPageThumbnails()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 10);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var pageThumbnails = doc.QuerySelectorAll("img[alt^='Page']");
        Assert.True(pageThumbnails.Length > 0);
    }

    [Fact]
    public async Task DetailPage_PageThumbnails_LinkToReader()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 5);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var pageLinks = doc.QuerySelectorAll("a[href*='/Read/1/']");
        Assert.True(pageLinks.Length > 0);
    }

    [Fact]
    public async Task DetailPage_LimitsPageThumbnails_To20()
    {
        _factory.MockHandler.MangaById[1] = TestData.CreateManga(1, totalPages: 50);

        var response = await _client.GetAsync("/Manga/Detail/1");
        var doc = await ParseHtml(response);

        var pageThumbnails = doc.QuerySelectorAll("img[alt^='Page']");
        Assert.Equal(20, pageThumbnails.Length);

        // Should show "+30 more"
        Assert.Contains("+30 more", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_NotFound_ShowsNotFoundMessage()
    {
        // ID 999 is not in MockHandler.MangaById
        var response = await _client.GetAsync("/Manga/Detail/999");
        var doc = await ParseHtml(response);

        Assert.Contains("Manga not found", doc.DocumentElement.TextContent);
    }

    [Fact]
    public async Task DetailPage_NotFound_ShowsBackToLibraryLink()
    {
        var response = await _client.GetAsync("/Manga/Detail/999");
        var doc = await ParseHtml(response);

        var backLink = doc.QuerySelectorAll("a")
            .FirstOrDefault(a => a.TextContent.Contains("Back to Library"));
        Assert.NotNull(backLink);
    }

    [Fact]
    public async Task DetailPage_HidesDescription_WhenNull()
    {
        _factory.MockHandler.MangaById[3] = TestData.CreateManga(3, description: null);

        var response = await _client.GetAsync("/Manga/Detail/3");
        var doc = await ParseHtml(response);

        // The metadata section should exist but no paragraph for description
        var descParagraphs = doc.QuerySelectorAll("p.text-base-content\\/70");
        Assert.Empty(descParagraphs);
    }

    [Fact]
    public async Task DetailPage_HidesRating_WhenNull()
    {
        _factory.MockHandler.MangaById[3] = TestData.CreateManga(3, rating: null);

        var response = await _client.GetAsync("/Manga/Detail/3");
        var doc = await ParseHtml(response);

        var ratingIcon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "star");
        Assert.Null(ratingIcon);
    }
}
