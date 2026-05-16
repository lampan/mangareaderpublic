using MangaReaderV3Web.Htmx.Services;

namespace MangaReaderV3Web.Htmx.Tests.Services;

public class BrowserApiUrlBuilderTests
{
    [Fact]
    public void For_UsesApiRelativeBaseByDefault()
    {
        var builder = new BrowserApiUrlBuilder((string?)null);

        var url = builder.For("api/Manga/thumbnail/42");

        Assert.Equal("/api/Manga/thumbnail/42", url);
    }

    [Fact]
    public void For_UsesConfiguredAbsoluteBase()
    {
        var builder = new BrowserApiUrlBuilder("http://localhost:5002");

        var url = builder.For("api/Manga/thumbnail/42");

        Assert.Equal("http://localhost:5002/api/Manga/thumbnail/42", url);
    }

    [Fact]
    public void For_UsesConfiguredAbsoluteApiBaseWithoutTrailingSlash()
    {
        var builder = new BrowserApiUrlBuilder("http://localhost:5002/api");

        var url = builder.For("api/Manga/thumbnail/42");

        Assert.Equal("http://localhost:5002/api/Manga/thumbnail/42", url);
    }

    [Fact]
    public void For_UsesConfiguredAbsoluteApiBaseWithTrailingSlash()
    {
        var builder = new BrowserApiUrlBuilder("http://localhost:5002/api/");

        var url = builder.For("api/Manga/thumbnail/42");

        Assert.Equal("http://localhost:5002/api/Manga/thumbnail/42", url);
    }
}
