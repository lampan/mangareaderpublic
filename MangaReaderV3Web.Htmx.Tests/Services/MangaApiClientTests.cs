using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Services;

public class MangaApiClientTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    [Fact]
    public async Task AdvancedSearchAsync_PostsToCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);
        var request = new AdvancedSearchRequest { Term = "test", PageNumber = 1, PageSize = 24 };

        await client.AdvancedSearchAsync(request);

        var captured = _handler.CapturedRequests.Single();
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal("/api/Manga/search/advanced", captured.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task AdvancedSearchAsync_SendsSearchTermInBody()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.AdvancedSearchAsync(new AdvancedSearchRequest { Term = "dragon ball" });

        Assert.NotNull(_handler.LastSearchRequest);
        Assert.Equal("dragon ball", _handler.LastSearchRequest.Term);
    }

    [Fact]
    public async Task AdvancedSearchAsync_SendsSortParameters()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.AdvancedSearchAsync(new AdvancedSearchRequest
        {
            SortBy = "title",
            Descending = false,
            PageNumber = 2,
            PageSize = 24
        });

        Assert.Equal("title", _handler.LastSearchRequest!.SortBy);
        Assert.False(_handler.LastSearchRequest.Descending);
        Assert.Equal(2, _handler.LastSearchRequest.PageNumber);
    }

    [Fact]
    public async Task AdvancedSearchAsync_SendsCategoryIds()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.AdvancedSearchAsync(new AdvancedSearchRequest { CategoryIds = [1, 2, 3] });

        Assert.Equal([1, 2, 3], _handler.LastSearchRequest!.CategoryIds);
    }

    [Fact]
    public async Task AdvancedSearchAsync_ReturnsDeserializedResult()
    {
        _handler.SearchResult = TestData.CreatePagedResult(itemCount: 3, totalCount: 30, pageNumber: 2);
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var result = await client.AdvancedSearchAsync(new AdvancedSearchRequest());

        Assert.Equal(3, result.Items.Count);
        Assert.Equal(30, result.TotalCount);
        Assert.Equal(2, result.PageNumber);
    }

    [Fact]
    public async Task AdvancedSearchAsync_IncludesJwtTokenWhenInSession()
    {
        var session = new TestSession();
        session.SetString("JwtToken", "my-jwt-token");
        var client = PageModelTestHelper.CreateMangaApiClient(_handler, session);

        await client.AdvancedSearchAsync(new AdvancedSearchRequest());

        var captured = _handler.CapturedRequests.Single();
        Assert.Equal("Bearer", captured.Headers.Authorization?.Scheme);
        Assert.Equal("my-jwt-token", captured.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task AdvancedSearchAsync_NoAuthHeaderWithoutSession()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.AdvancedSearchAsync(new AdvancedSearchRequest());

        var captured = _handler.CapturedRequests.Single();
        Assert.Null(captured.Headers.Authorization);
    }

    [Fact]
    public async Task GetCategoriesAsync_GetsCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.GetCategoriesAsync();

        var captured = _handler.CapturedRequests.Single();
        Assert.Equal(HttpMethod.Get, captured.Method);
        Assert.Equal("/api/Manga/categories", captured.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetCategoriesAsync_ReturnsDeserializedCategories()
    {
        _handler.CategoriesResult = TestData.CreateFlatCategories();
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var result = await client.GetCategoriesAsync();

        Assert.Equal(3, result.Count);
        Assert.Equal("Action", result[0].CategoryName);
    }

    [Fact]
    public async Task GetMangaByIdAsync_GetsCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.GetMangaByIdAsync(42);

        var captured = _handler.CapturedRequests.Single();
        Assert.Equal("/api/Manga/42", captured.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetMangaByIdAsync_ReturnsMangaWhenFound()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var result = await client.GetMangaByIdAsync(1);

        Assert.NotNull(result);
        Assert.Equal("Test Manga 1", result.Title);
        Assert.Equal(1, result.MangaId);
    }

    [Fact]
    public async Task GetMangaByIdAsync_ReturnsNullWhenNotFound()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var result = await client.GetMangaByIdAsync(999);

        Assert.Null(result);
    }

    [Fact]
    public void GetThumbnailUrl_ReturnsCorrectFormat()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var url = client.GetThumbnailUrl(42);

        Assert.Equal("/api/Manga/thumbnail/42", url);
    }

    [Fact]
    public void GetPageUrl_ReturnsCorrectFormat()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var url = client.GetPageUrl(42, 5);

        Assert.Equal("/api/Manga/42/page/5", url);
    }

    [Fact]
    public void GetPageUrlPrefix_ReturnsCorrectFormat()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var url = client.GetPageUrlPrefix(42);

        Assert.Equal("/api/Manga/42/page/", url);
    }

    [Fact]
    public async Task GetSearchSuggestionsAsync_GetsCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.GetSearchSuggestionsAsync("female");

        var captured = _handler.CapturedRequests.Last();
        Assert.Equal(HttpMethod.Get, captured.Method);
        Assert.Equal("/api/Manga/search/suggestions", captured.RequestUri!.AbsolutePath);
        Assert.Contains("query=female", captured.RequestUri!.Query);
    }

    [Fact]
    public async Task GetSearchSuggestionsAsync_ReturnsSuggestions()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var suggestions = await client.GetSearchSuggestionsAsync("artist");

        Assert.NotEmpty(suggestions);
    }

    [Fact]
    public async Task GetAllReadingProgressAsync_GetsCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        await client.GetAllReadingProgressAsync();

        var captured = _handler.CapturedRequests.Last();
        Assert.Equal(HttpMethod.Get, captured.Method);
        Assert.Equal("/api/user/reading/progress", captured.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetReadingProgressAsync_ReturnsProgressWhenExists()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var progress = await client.GetReadingProgressAsync(1);

        Assert.NotNull(progress);
        Assert.Equal(1, progress!.MangaId);
    }

    [Fact]
    public async Task UpdateReadingProgressAsync_PutsPayload()
    {
        var client = PageModelTestHelper.CreateMangaApiClient(_handler);

        var ok = await client.UpdateReadingProgressAsync(1, 9, 10);

        Assert.True(ok);
        var captured = _handler.CapturedRequests.Last();
        Assert.Equal(HttpMethod.Put, captured.Method);
        Assert.Equal("/api/user/reading/progress/1", captured.RequestUri!.AbsolutePath);
        Assert.NotNull(_handler.LastUpdateProgressRequest);
        Assert.Equal(9, _handler.LastUpdateProgressRequest!.CurrentPage);
        Assert.Equal(10, _handler.LastUpdateProgressRequest.SessionDurationSeconds);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
