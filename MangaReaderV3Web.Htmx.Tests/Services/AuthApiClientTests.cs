using MangaReaderV3Web.Htmx.Tests.Helpers;
using System.Text.Json;

namespace MangaReaderV3Web.Htmx.Tests.Services;

public class AuthApiClientTests : IDisposable
{
    private readonly MockApiHandler _handler = new();

    [Fact]
    public async Task LoginAsync_PostsToCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        await client.LoginAsync("user", "pass");

        var captured = _handler.CapturedRequests.Single();
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal("/api/Auth/login", captured.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task LoginAsync_ReturnsSuccessWithTokens()
    {
        _handler.LoginShouldSucceed = true;
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        var result = await client.LoginAsync("user", "pass");

        Assert.True(result.Success);
        Assert.Equal("test-jwt-token", result.Token);
        Assert.Equal("test-refresh-token", result.RefreshToken);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task LoginAsync_ReturnsErrorOnFailure()
    {
        _handler.LoginShouldSucceed = false;
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        var result = await client.LoginAsync("bad", "creds");

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Null(result.Token);
    }

    [Fact]
    public async Task LoginAsync_SendsEmailAndPasswordPayload()
    {
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        await client.LoginAsync("user@test.com", "pass");

        var body = _handler.LastAuthRequestBody;
        Assert.False(string.IsNullOrWhiteSpace(body));
        using var json = JsonDocument.Parse(body);

        Assert.Equal("user@test.com", json.RootElement.GetProperty("email").GetString());
        Assert.Equal("pass", json.RootElement.GetProperty("password").GetString());
        Assert.False(json.RootElement.TryGetProperty("username", out _));
    }

    [Fact]
    public async Task RegisterAsync_PostsToCorrectEndpoint()
    {
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        await client.RegisterAsync("user", "user@test.com", "password");

        var captured = _handler.CapturedRequests.Single();
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal("/api/Auth/register", captured.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task RegisterAsync_ReturnsSuccessOnOk()
    {
        _handler.RegisterShouldSucceed = true;
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        var result = await client.RegisterAsync("user", "user@test.com", "password");

        Assert.True(result.Success);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task RegisterAsync_ReturnsErrorOnFailure()
    {
        _handler.RegisterShouldSucceed = false;
        var client = PageModelTestHelper.CreateAuthApiClient(_handler);

        var result = await client.RegisterAsync("user", "user@test.com", "password");

        Assert.False(result.Success);
        Assert.Equal("Username already exists", result.Error);
    }

    public void Dispose()
    {
        _handler.Dispose();
        GC.SuppressFinalize(this);
    }
}
