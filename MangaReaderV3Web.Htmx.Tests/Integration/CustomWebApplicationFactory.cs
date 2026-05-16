using MangaReaderV3Web.Htmx.Tests.Helpers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public MockApiHandler MockHandler { get; } = new();

    /// <summary>
    /// Set to false (default) to bypass the global auth gate so existing public-page
    /// tests stay green without faking a logged-in user. Override per-fixture by setting
    /// this to true before instantiating the factory to exercise the gate itself.
    /// </summary>
    public bool RequireAuthentication { get; set; } = false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureLogging(logging =>
        {
            // Avoid Windows EventLog provider in test host environments without EventLog write access.
            logging.ClearProviders();
        });

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:RequireAuthentication"] = RequireAuthentication ? "true" : "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Prevent platform-specific key-ring encryption issues in test hosts.
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());

            // Replace the "MangaApi" HttpClient handler with our mock
            services.AddHttpClient("MangaApi")
                .ConfigurePrimaryHttpMessageHandler(() => MockHandler);
        });
    }
}
