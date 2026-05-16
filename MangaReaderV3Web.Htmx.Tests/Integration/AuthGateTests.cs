namespace MangaReaderV3Web.Htmx.Tests.Integration;

/// <summary>
/// Verifies the global auth gate fires when Security:RequireAuthentication=true.
/// Existing test suites all run with the gate disabled (the factory's default), so
/// this fixture flips it on to exercise the lockdown specifically.
/// </summary>
public class AuthGateTests : IClassFixture<AuthGateTests.LockedFactory>
{
    private readonly HttpClient _client;

    public AuthGateTests(LockedFactory factory)
    {
        _client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    [Fact]
    public async Task AnonymousRequest_ToProtectedPage_RedirectsToLogin()
    {
        var response = await _client.GetAsync("/Manga");

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.Contains("/Login", response.Headers.Location!.ToString());
        Assert.Contains("returnUrl", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task AnonymousHtmxRequest_ToProtectedPage_ReturnsHxRedirect()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga");
        request.Headers.Add("HX-Request", "true");

        var response = await _client.SendAsync(request);

        // HX-Redirect is delivered as a 200 with the header so HTMX can navigate.
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("HX-Redirect"),
            "Expected HX-Redirect header for HTMX requests instead of standard 302.");
    }

    [Fact]
    public async Task LoginPage_RemainsAnonymousReachable()
    {
        var response = await _client.GetAsync("/Login");

        response.EnsureSuccessStatusCode();
    }

    public class LockedFactory : CustomWebApplicationFactory
    {
        public LockedFactory() => RequireAuthentication = true;
    }
}
